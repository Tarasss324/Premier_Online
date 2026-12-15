"""Offline tests for the reporting implementation (no credentials or network)."""
import contextlib
import io
import json
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import xml.etree.ElementTree as ET
import zipfile

from ci_common import matrix, write_json
from run_suite import minimal_trx, preflight, sanitize
import trx_report as report


def fixture(outcomes=('Passed', 'Failed', 'NotExecuted')):
    results = []
    defs = []
    for i, outcome in enumerate(outcomes):
        defs.append(f'<UnitTest id="id{i}"><TestMethod className="TestProject.Tests.Example" name="Test{i}"/></UnitTest>')
        results.append(f'<UnitTestResult testId="id{i}" executionId="exec{i}" testName="Test{i}" outcome="{outcome}" duration="00:00:0{i+1}.0000000"><Output><ErrorInfo><Message>password: example-value {"x"*230}</Message><StackTrace>do not export</StackTrace></ErrorInfo><StdOut>do not export</StdOut></Output></UnitTestResult>')
    return ('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">'
            '<Times start="2026-12-15T12:00:00.0000000Z" finish="2026-12-15T12:00:04.0000000Z"/>'
            f'<TestDefinitions>{"".join(defs)}</TestDefinitions><Results>{"".join(results)}</Results>'
            f'<ResultSummary outcome="Completed"><Counters total="{len(outcomes)}"/></ResultSummary></TestRun>')


class ScriptTests(unittest.TestCase):
    def test_matrix(self):
        with patch.dict(os.environ, {'CI_BROWSERS': 'chromium firefox webkit'}):
            self.assertEqual(len(matrix()), 8)
        with patch.dict(os.environ, {'CI_BROWSERS': 'chromium chromium'}):
            self.assertEqual(len(matrix()), 4)
        with patch.dict(os.environ, {'CI_BROWSERS': 'invalid'}):
            with self.assertRaises(ValueError):
                matrix()

    def test_trx_parse_and_redaction(self):
        with tempfile.TemporaryDirectory() as tmp, patch.dict(os.environ, {'WP_APP_PASSWORD': 'example-value'}):
            raw, clean = Path(tmp)/'raw.trx', Path(tmp)/'clean.trx'
            raw.write_text(fixture(), encoding='utf-8')
            minimal_trx(raw, clean)
            text = clean.read_text(encoding='utf-8')
            self.assertNotIn('example-value', text)
            self.assertNotIn('do not export', text)
            rows, gaps, span = report.parse_trx(clean, {'id': 'unit-none', 'suite': 'unit', 'browser': 'none'})
            self.assertEqual(gaps, [])
            self.assertEqual(report.stats(rows), {'passed':1,'failed':1,'skipped':1,'other':0,'total':3})
            self.assertEqual(report.pct(report.rate(report.stats(rows), 'passed')), '33.3%')
            self.assertEqual(span[1]-span[0], 4)
            self.assertEqual(rows[1]['class'], 'TestProject.Tests.Example')
            self.assertLessEqual(len(rows[1]['error']), 200)
            self.assertEqual(rows[1]['duration'], 2.0)
            self.assertEqual(len(report.progress(report.stats(rows)).split()[0]), 10)

    def test_unknown_and_duplicate(self):
        with tempfile.TemporaryDirectory() as tmp:
            file = Path(tmp)/'test.trx'
            text = fixture(('Aborted','Passed')).replace('executionId="exec1"','executionId="exec0"')
            file.write_text(text, encoding='utf-8')
            rows, gaps, _ = report.parse_trx(file, {})
            self.assertEqual(len(rows), 1)
            self.assertEqual(rows[0]['status'], 'other')
            self.assertTrue(any('Duplicate' in g for g in gaps))
            self.assertTrue(any('counter' in g for g in gaps))
            self.assertEqual(report.pct(report.rate(report.stats([]), 'passed')), 'N/A')

    def test_stage_and_api_preflight(self):
        with patch.dict(os.environ, {'BASE_URL': 'https://www.premieronline.com', 'CI_WORDPRESS_ENABLED': 'false'}):
            self.assertIn('production is blocked', preflight('premier'))
            self.assertIn('CI_WORDPRESS_ENABLED', preflight('wordpress'))
        with patch.dict(os.environ, {'WP_USER':'test-user','WP_APP_PASSWORD':'test-password','CI_WORDPRESS_ENABLED':'true'}):
            self.assertIsNone(preflight('wordpress'))

    def test_history(self):
        current = {'schema':1,'complete':True,'context':{'branch':'main'},'signature':'same','pass_rate':80}
        old = {**current, 'pass_rate':75}
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, 'w') as z:
            z.writestr('history.json', json.dumps(old))
        runs = {'workflow_runs':[{'run_number':2,'id':22,'run_attempt':1,'head_repository':{'full_name':'x/y'}}]}
        artifacts = {'artifacts':[{'id':11,'name':'ci-history-1','expired':False,'size_in_bytes':100}]}
        with patch.dict(os.environ, {'GH_TOKEN':'fake','GITHUB_REPOSITORY':'x/y','GITHUB_EVENT_NAME':'push','CI_BRANCH':'main','GITHUB_RUN_NUMBER':'3'}):
            with patch.object(report, 'gh', side_effect=[json.dumps(runs).encode(),json.dumps(artifacts).encode(),buf.getvalue()]):
                self.assertEqual(report.previous(current), (75,2))
            with patch.object(report, 'gh', side_effect=[json.dumps(runs).encode(),json.dumps(artifacts).encode(),buf.getvalue()]):
                self.assertIsNone(report.previous({**current,'signature':'different'}))

    def aggregate(self, outcomes, mode='complete'):
        with tempfile.TemporaryDirectory() as tmp:
            inp, out = Path(tmp)/'input', Path(tmp)/'out'
            with patch.dict(os.environ, {'CI_BROWSERS':'chromium','CI_TRUSTED':'false' if mode=='restricted' else 'true','GITHUB_RUN_ATTEMPT':'1','GITHUB_STEP_SUMMARY':str(Path(tmp)/'step.md')}):
                for entry in matrix():
                    folder = inp/f'trx-1-{entry["id"]}'
                    if mode == 'missing' and entry['suite']=='premier':
                        continue
                    restricted = mode=='restricted' and entry['suite'] in {'premier','wordpress'}
                    write_json(folder/'manifest.json', {**entry, 'state':'restricted' if restricted else 'reported', 'reason':'fork' if restricted else '', 'exit_code':int('Failed' in outcomes)})
                    if not restricted:
                        (folder/'results.trx').write_text(fixture(outcomes),encoding='utf-8')
                with patch('sys.argv',['trx_report.py','--input',str(inp),'--output',str(out),'--no-history']), contextlib.redirect_stdout(io.StringIO()):
                    result = report.main()
                md = (out/'summary.md').read_text(encoding='utf-8')
                self.assertEqual(md,(Path(tmp)/'step.md').read_text(encoding='utf-8'))
                return result,md,json.loads((out/'history.json').read_text())

    def test_complete_and_failed(self):
        code,md,history=self.aggregate(('Passed','NotExecuted'))
        self.assertEqual(code,0)
        self.assertIn('50.0%',md)
        self.assertIn('WorldPressApi',md)
        self.assertTrue(history['complete'])
        code,md,history=self.aggregate(('Passed','Failed'))
        self.assertEqual(code,1)
        self.assertIn('FAILED',md)
        self.assertTrue(history['complete'])

    def test_incomplete_and_fork(self):
        code,md,history=self.aggregate(('Passed',),'missing')
        self.assertEqual(code,1)
        self.assertIn('INCOMPLETE',md)
        self.assertFalse(history['complete'])
        code,md,history=self.aggregate(('Passed',),'restricted')
        self.assertEqual(code,0)
        self.assertIn('INCOMPLETE',md)
        self.assertFalse(history['complete'])

    def test_bad_or_empty_trx(self):
        with tempfile.TemporaryDirectory() as tmp:
            p=Path(tmp)/'test.trx'
            p.write_text('bad xml')
            with self.assertRaises(ET.ParseError):
                report.parse_trx(p,{})
            p.write_text(fixture(()))
            rows,gaps,_=report.parse_trx(p,{})
            self.assertEqual(rows,[])
            self.assertIn('Zero recorded tests.',gaps)

if __name__ == '__main__':
    unittest.main()
