"""Run one suite, collect a minimal TRX and record configuration/runner failures."""
import argparse
import base64
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from urllib.parse import urlsplit

from ci_common import SUITES, write_json

SECRET_NAMES = ('TEST_USER_EMAIL', 'TEST_USER_PASSWORD', 'WP_USER', 'WP_APP_PASSWORD')


def sanitize(value):
    text = str(value or '')
    secrets = [os.environ.get(key, '') for key in SECRET_NAMES]
    user, password = os.environ.get('WP_USER', ''), os.environ.get('WP_APP_PASSWORD', '')
    if user and password:
        secrets.append(base64.b64encode(f'{user}:{password}'.encode()).decode())
    for secret in sorted(set(filter(None, secrets)), key=len, reverse=True):
        text = text.replace(secret, '[REDACTED]')
    text = re.sub(r'(?i)(authorization\s*[:=]\s*(?:basic|bearer)\s+)\S+', r'\1[REDACTED]', text)
    text = re.sub(r'(?i)((?:password|token|secret|api[_-]?key)\s*[:=]\s*)\S+', r'\1[REDACTED]', text)
    return text


def local(tag):
    return tag.rsplit('}', 1)[-1]


def minimal_trx(source, target):
    """Whitelist result fields; omit stdout, stack traces, attachments and machine metadata."""
    root = ET.parse(source).getroot()
    if local(root.tag) != 'TestRun':
        raise ValueError('Unexpected TRX root')
    clean = ET.Element('TestRun')
    allowed = {
        'Times': ('start', 'finish'), 'TestDefinitions': (), 'UnitTest': ('id',),
        'TestMethod': ('className', 'name'), 'Results': (),
        'UnitTestResult': ('testId', 'executionId', 'testName', 'outcome', 'duration', 'startTime', 'endTime'),
        'Output': (), 'ErrorInfo': (), 'Message': (), 'ResultSummary': ('outcome',),
        'Counters': ('total', 'executed', 'passed', 'failed', 'notExecuted', 'error', 'timeout', 'aborted', 'inconclusive'),
        'InnerResults': (),
    }

    def copy(parent, node):
        tag = local(node.tag)
        if tag not in allowed:
            return
        new = ET.SubElement(parent, tag, {k: (sanitize(node.attrib[k]) if k in {'className', 'name', 'testName'} else node.attrib[k]) for k in allowed[tag] if k in node.attrib})
        if tag == 'Message':
            new.text = ' '.join(sanitize(node.text).split())[:200]
        for child in node:
            copy(new, child)

    for child in root:
        copy(clean, child)
    ET.ElementTree(clean).write(target, encoding='utf-8', xml_declaration=True)


def preflight(suite):
    if suite == 'premier':
        url = os.environ.get('BASE_URL', '')
        policy = json.loads(Path('Config/environments.json').read_text(encoding='utf-8'))
        try:
            parsed = urlsplit(url)
            host = (parsed.hostname or '').lower().rstrip('.')
            production = {h.lower().rstrip('.') for h in policy['ProductionHosts']}
            stage = {h.lower().rstrip('.') for h in policy['AllowedHosts']['stage']}
            valid = (parsed.scheme == 'https' and host and host in stage and host not in production
                     and not parsed.username and not parsed.password and not parsed.query and not parsed.fragment)
        except ValueError:
            valid = False
        if not valid:
            return 'Configure a dedicated HTTPS stage host in Config/environments.json and PREMIER_STAGE_URL; production is blocked.'
        if not all(os.environ.get(k, '').strip() for k in ('TEST_USER_EMAIL', 'TEST_USER_PASSWORD')):
            return 'Configure TEST_USER_EMAIL and TEST_USER_PASSWORD for complete Premier UI coverage.'
    if suite == 'wordpress':
        if os.environ.get('CI_WORDPRESS_ENABLED') != 'true':
            return 'Set CI_WORDPRESS_ENABLED=true only after confirming the dev WordPress instance may be modified by CI.'
        if not all(os.environ.get(k, '').strip() for k in ('WP_USER', 'WP_APP_PASSWORD')):
            return 'Configure WP_USER and WP_APP_PASSWORD.'
    return None


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--id', required=True)
    p.add_argument('--suite', choices=SUITES, required=True)
    p.add_argument('--browser', required=True)
    p.add_argument('--output', type=Path, required=True)
    p.add_argument('--finalize', action='store_true')
    args = p.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    manifest = args.output / 'manifest.json'
    meta = {'id': args.id, 'suite': args.suite, 'browser': args.browser}
    restricted = args.suite in {'premier', 'wordpress'} and os.environ.get('CI_TRUSTED') != 'true'
    if args.finalize:
        if not manifest.exists():
            meta.update(state='restricted' if restricted else 'infrastructure_error',
                        reason='Fork/Dependabot PR: secrets unavailable.' if restricted else 'Test execution did not reach the runner (checkout, build, browser installation or cancellation).')
            write_json(manifest, meta)
        return 0
    if restricted:
        meta.update(state='restricted', reason='Fork/Dependabot PR: secrets unavailable.')
        write_json(manifest, meta)
        return 0
    reason = preflight(args.suite)
    if reason:
        meta.update(state='blocked', reason=reason)
        write_json(manifest, meta)
        print(reason)
        return 1
    raw_dir = Path(os.environ.get('RUNNER_TEMP', '/tmp')) / f'raw-trx-{args.id}'
    raw_dir.mkdir(parents=True, exist_ok=True)
    raw = raw_dir / 'results.trx'
    raw.unlink(missing_ok=True)
    env = dict(os.environ, TEST_ENV='stage', ALLOW_PRODUCTION_TESTS='false')
    if args.browser != 'none':
        env['PLAYWRIGHT_BROWSER'] = args.browser
        env.pop('HEADED', None)
    cmd = ['dotnet', 'test', 'TestProject.csproj', '-c', 'Release', '--no-build', '--no-restore',
           '--filter', SUITES[args.suite][2], '--logger', 'trx;LogFileName=results.trx', '--results-directory', str(raw_dir)]
    try:
        result = subprocess.run(cmd, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                text=True, errors='replace', timeout=1200)
        # No raw test output in public CI logs; details are in the reduced TRX.
        meta['exit_code'] = result.returncode
        if not raw.is_file():
            meta.update(state='infrastructure_error', reason='dotnet test produced no TRX.')
        else:
            minimal_trx(raw, args.output / 'results.trx')
            meta.update(state='reported', reason='')
    except (OSError, subprocess.TimeoutExpired, ET.ParseError, ValueError) as exc:
        meta.update(state='infrastructure_error', reason=f'Test runner or TRX processing failed: {type(exc).__name__}.')
    finally:
        raw.unlink(missing_ok=True)
        write_json(manifest, meta)
    print(f"{args.id}: {meta['state']}; dotnet exit={meta.get('exit_code', 'N/A')}")
    return meta.get('exit_code', 1) if meta['state'] == 'reported' else 1


if __name__ == '__main__':
    sys.exit(main())
