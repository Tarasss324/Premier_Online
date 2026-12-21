#!/usr/bin/env python3
"""Offline contract tests: real Bash/PowerShell/runner with a synthetic dotnet executable.
No SDK, browser, HTTP, credentials, workflows or Telegram calls from these tests.
"""
import json
import os
from pathlib import Path
import subprocess
import shutil
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
STUB = r'''#!/usr/bin/env python3
import json, os, sys
from pathlib import Path
from xml.sax.saxutils import escape
args = sys.argv[1:]
with open(os.environ['QG_CALLS'], 'a') as log:
    log.write(json.dumps(args) + '\n')
kind = args[0]
if kind == 'restore': sys.exit(int(os.getenv('QG_RESTORE_EXIT', '0')))
if kind == 'build': sys.exit(int(os.getenv('QG_BUILD_EXIT', '0')))
if kind == 'format': sys.exit(int(os.getenv('QG_FORMAT_EXIT', '0')))
if kind == 'test':
    group = 'reporter' if 'TestReporting.Tests' in args[1] else 'suite'
    folder = Path(args[args.index('--results-directory') + 1]); folder.mkdir(parents=True, exist_ok=True)
    behavior = os.getenv('QG_TRX_' + group.upper(), 'passed')
    code = int(os.getenv('QG_EXIT_' + group.upper(), '0'))
    path = folder / (group + '.trx')
    if behavior == 'missing': sys.exit(code)
    if behavior == 'malformed': path.write_text('<bad'); sys.exit(code)
    if behavior == 'dtd': path.write_text('<!DOCTYPE TestRun [<!ENTITY xxe SYSTEM "file:///not-allowed">]><TestRun>&xxe;</TestRun>'); sys.exit(code)
    outcome = {'passed': 'Passed', 'failed': 'Failed', 'skipped': 'NotExecuted', 'unknown': 'Novel'}.get(behavior, 'Passed')
    total = 0 if behavior == 'zero' else 1
    executed = int(total > 0 and outcome in ('Passed', 'Failed'))
    passed = int(total > 0 and outcome == 'Passed'); failed = int(total > 0 and outcome == 'Failed')
    if behavior == 'mixed': total = 2
    reported = 9 if behavior == 'inconsistent' else total
    result = '' if not total else '<UnitTestResult testId="1" testName="Synthetic" outcome="' + outcome + '"/>'
    if behavior == 'mixed': result += '<UnitTestResult testId="2" testName="Skipped" outcome="NotExecuted"/>'
    path.write_text('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>' + result +
        '</Results><ResultSummary outcome="Completed"><Counters total="' + str(reported) + '" executed="' + str(executed) +
        '" passed="' + str(passed) + '" failed="' + str(failed) + '"/></ResultSummary></TestRun>')
    sys.exit(code)
if kind == 'run': sys.exit(int(os.getenv('QG_REPORT_EXIT', '0')))
sys.exit(0)
'''


class GateContract(unittest.TestCase):
    def run_gate(self, args=(), values=None):
        with tempfile.TemporaryDirectory(prefix='quality-gate-contract-') as temp:
            folder = Path(temp)
            stub = folder / 'dotnet'
            stub.write_text(STUB)
            stub.chmod(0o755)
            env = {key: value for key, value in os.environ.items()
                   if not key.startswith(('GITHUB_', 'INPUT_', 'QG_', 'RAW_RESULTS', 'PREFLIGHT_'))}
            env.update(PATH=temp + os.pathsep + env['PATH'], QG_CALLS=str(folder / 'calls.jsonl'))
            env.update(values or {})
            git = folder / 'git'
            git.write_text('#!/usr/bin/env python3\nimport os, subprocess, sys\n' +
                           'result = subprocess.run([' + repr(shutil.which('git')) + '] + sys.argv[1:])\n' +
                           'if os.getenv("QG_EXTRA_PROJECT") and sys.argv[1:] == ["ls-files", "--", "*.cs", "*.csproj"]: print(os.environ["QG_EXTRA_PROJECT"])\n' +
                           'if os.getenv("QG_CHANGED_SOURCE") and sys.argv[1:] == ["diff", "--name-only", "HEAD", "--", "*.cs"]: print(os.environ["QG_CHANGED_SOURCE"])\n' +
                           'sys.exit(result.returncode)\n')
            git.chmod(0o755)
            if env.get('QG_EXTRA_PROJECT'):
                source = folder / 'Forbidden.csproj'; source.write_text('<Project><TargetFramework>net9.0</TargetFramework></Project>')
                env['QG_EXTRA_PROJECT'] = str(source)
            if env.get('QG_CHANGED_SOURCE'):
                source = folder / 'Changed.cs'; source.write_text('class Changed {}')
                env['QG_CHANGED_SOURCE'] = str(source)
            if env.get('GITHUB_EVENT_NAME'):
                env['RAW_RESULTS'] = str(folder / 'ci-raw')
                env['GITHUB_OUTPUT'] = str(folder / 'github-output')
            result = subprocess.run([str(ROOT / 'scripts/quality-gate.sh'), '--output', str(folder / 'output'), *args],
                                    cwd=ROOT, env=env, text=True, capture_output=True, timeout=60)
            files = list(folder.glob('output/*/quality-gate.json'))
            report = json.loads(files[0].read_text()) if files else None
            calls = [json.loads(line) for line in (folder / 'calls.jsonl').read_text().splitlines()] if (folder / 'calls.jsonl').exists() else []
            return result, report, calls

    def test_full_success_leaves_manual_checks_pending(self):
        result, report, calls = self.run_gate(['--allow-tests'])
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(report['automated_status'], 'PASSED')
        self.assertEqual(report['status'], 'PASSED WITH WARNINGS')
        self.assertEqual([r['executed'] for r in report['test_runs']], [1, 1])
        self.assertEqual(report['checks']['Q7']['status'], 'NOT RUN')
        self.assertEqual(len([c for c in calls if c[0] == 'test']), 2)

    def test_permission_blocks_before_build_or_test(self):
        result, report, calls = self.run_gate()
        self.assertEqual(result.returncode, 2)
        self.assertEqual(report['status'], 'BLOCKED')
        self.assertEqual(calls, [])

    def test_operations_permission_is_independent(self):
        result, report, calls = self.run_gate(['--site', 'WordPress', '--allow-tests'])
        self.assertEqual(result.returncode, 2)
        self.assertEqual(calls, [])

    def test_build_only_is_explicit_partial_scope(self):
        result, report, calls = self.run_gate(['--phase', 'build'])
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertEqual(report['checks']['Q4']['status'], 'NOT APPLICABLE')
        self.assertFalse(any(c[0] == 'test' for c in calls))

    def test_explicit_skip_does_not_claim_passing(self):
        result, report, calls = self.run_gate(['--skip-tests'])
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertEqual(report['status'], 'NOT RUN')
        self.assertFalse(any(c[0] == 'test' for c in calls))

    def test_build_failure_preserves_exit(self):
        result, report, calls = self.run_gate(['--allow-tests'], {'QG_BUILD_EXIT': '17'})
        self.assertEqual(result.returncode, 17)
        self.assertEqual(report['checks']['Q1']['status'], 'FAILED')
        self.assertFalse(any(c[0] == 'test' for c in calls))

    def test_changed_source_format_failure_stops_execution(self):
        result, report, calls = self.run_gate(['--allow-tests'], {'QG_CHANGED_SOURCE': '1', 'QG_FORMAT_EXIT': '5'})
        self.assertEqual(result.returncode, 5)
        self.assertEqual(report['checks']['Q2']['status'], 'FAILED')
        self.assertFalse(any(c[0] == 'test' for c in calls))

    def test_architecture_violation_stops_execution(self):
        result, report, calls = self.run_gate(['--allow-tests'], {'QG_EXTRA_PROJECT': '1'})
        self.assertEqual(result.returncode, 1)
        self.assertEqual(report['checks']['Q3']['status'], 'FAILED')
        self.assertFalse(any(c[0] == 'test' for c in calls))

    def test_mixed_skipped_tests_remain_visible_as_warning(self):
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'], {'QG_TRX_SUITE': 'mixed'})
        self.assertEqual(result.returncode, 0, result.stdout)
        self.assertEqual(report['checks']['Q4']['status'], 'PASSED WITH WARNINGS')
        self.assertEqual(report['test_runs'][0]['skipped'], 1)

    def test_restore_failure_is_blocked(self):
        result, report, calls = self.run_gate(['--allow-tests'], {'QG_RESTORE_EXIT': '3'})
        self.assertEqual(result.returncode, 2)
        self.assertEqual(report['status'], 'BLOCKED')

    def test_primary_suite_failure_survives_reporter_failure(self):
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'],
                                            {'QG_EXIT_SUITE': '23', 'QG_EXIT_REPORTER': '19', 'QG_TRX_SUITE': 'failed'})
        self.assertEqual(result.returncode, 23)
        self.assertEqual(report['status'], 'FAILED')
        self.assertEqual(len([c for c in calls if c[0] == 'test']), 2)

    def test_native_exit_two_is_not_rewritten_as_gate_failure_one(self):
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'], {'QG_EXIT_SUITE': '2'})
        self.assertEqual(result.returncode, 2)
        self.assertEqual(report['status'], 'FAILED')

    def test_ci_uses_existing_event_policy_and_actual_profile(self):
        for event, expected in (('pull_request', 'TestCategory=Unit'), ('push', 'TestCategory=Unit|CaseId=AUTH-019')):
            with self.subTest(event=event):
                result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'],
                    {'GITHUB_EVENT_NAME': event, 'GITHUB_REF_NAME': 'main', 'DEFAULT_BRANCH': 'main',
                     'INPUT_PROFILE': 'Finmore-All'})
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                suite = next(c for c in calls if c[0] == 'test')
                self.assertEqual(suite[suite.index('--filter') + 1], expected)
                self.assertEqual(report['profile'], 'CI-Smoke' if event == 'push' else 'Unit')
                self.assertFalse(any(c[0] == 'run' for c in calls))

    def test_manual_unit_feature_branch_executes_only_local_tests(self):
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests', '--profile', 'Unit'],
            {'GITHUB_EVENT_NAME': 'workflow_dispatch', 'GITHUB_REF_NAME': 'feature/unit-validation',
             'DEFAULT_BRANCH': 'main', 'INPUT_PROFILE': 'Unit'})
        self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
        self.assertEqual(report['profile'], 'Unit')
        suite = next(c for c in calls if c[0] == 'test')
        self.assertEqual(suite[suite.index('--filter') + 1], 'TestCategory=Unit')
        self.assertEqual(len([c for c in calls if c[0] == 'test']), 2)
        self.assertFalse(any(c[0] == 'run' for c in calls))

    def test_all_catalog_profiles_resolve_on_feature_branches(self):
        profiles = json.loads((ROOT / 'Config/run-profiles.json').read_text())
        for profile, definition in profiles.items():
            with self.subTest(profile=profile):
                env = {key: value for key, value in os.environ.items()
                       if key not in ('GITHUB_OUTPUT', 'PREFLIGHT_STATUS_PATH')}
                env.update(GITHUB_EVENT_NAME='workflow_dispatch', GITHUB_REF_NAME='feature/profile-validation',
                           DEFAULT_BRANCH='main', INPUT_PROFILE=profile)
                result = subprocess.run(['pwsh', '-NoProfile', '-File', str(ROOT / 'tools/ci/Invoke-Tests.ps1'),
                                         '-Profile', profile, '-PlanOnly'],
                                        cwd=ROOT, env=env, text=True, capture_output=True, timeout=15)
                self.assertEqual(result.returncode, 0, result.stderr)
                plan = json.loads(result.stdout)
                self.assertEqual(plan['Profile'], profile)
                self.assertEqual(plan['Target'], definition['Target'])
                self.assertEqual(plan['Suite'], definition['Suite'])
                self.assertEqual(plan['GitHubEnvironment'], definition['GitHubEnvironment'])

    def test_feature_site_profiles_still_require_selected_credentials(self):
        for profile in ('WordPress-All', 'Finmore-All', 'Finmore-Smoke', 'Finmore-UI', 'Finmore-E2E'):
            with self.subTest(profile=profile):
                env = {key: value for key, value in os.environ.items()
                       if key not in ('GITHUB_OUTPUT', 'PREFLIGHT_STATUS_PATH')
                       and not key.startswith(('WP_', 'FINMORE_'))}
                env.update(GITHUB_EVENT_NAME='workflow_dispatch', GITHUB_REF_NAME='feature/profile-validation',
                           DEFAULT_BRANCH='main')
                result = subprocess.run(['pwsh', '-NoProfile', '-File', str(ROOT / 'tools/ci/Invoke-Tests.ps1'),
                                         '-Profile', profile, '-ValidateOnly', '-CheckCredentials'],
                                        cwd=ROOT, env=env, text=True, capture_output=True, timeout=15)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn('Missing selected-suite settings', result.stderr)

    def test_invalid_trx_never_passes_even_if_reporter_passes(self):
        for behavior in ('zero', 'skipped', 'missing', 'malformed', 'inconsistent', 'unknown', 'dtd'):
            with self.subTest(behavior=behavior):
                result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'], {'QG_TRX_SUITE': behavior})
                self.assertEqual(result.returncode, 1, result.stdout + result.stderr)
                self.assertEqual(report['status'], 'FAILED')

    def test_report_failure_fails_gate(self):
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests'], {'QG_REPORT_EXIT': '1'})
        self.assertEqual(result.returncode, 1)
        self.assertEqual(report['status'], 'FAILED')

    def test_filter_is_intersected_and_passed_as_one_argument(self):
        requested = 'Name=First|Name=Second'
        result, report, calls = self.run_gate(['--phase', 'test', '--allow-tests', '--filter', requested])
        self.assertEqual(result.returncode, 0, result.stdout)
        suite = next(c for c in calls if c[0] == 'test')
        self.assertEqual(suite[suite.index('--filter') + 1], '(TestCategory=Unit)&(' + requested + ')')

    def test_invalid_selection_never_calls_runner(self):
        for args in (['--mode', 'UNKNOWN'], ['--site', 'Premier'], ['--site', 'Finmore', '--profile', 'Unit'],
                     ['--unknown'], ['--workers', '8']):
            with self.subTest(args=args):
                result, report, calls = self.run_gate(args)
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(calls, [])


if __name__ == '__main__':
    unittest.main(verbosity=2)
