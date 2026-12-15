"""Aggregate CI TRX files, produce Markdown/Telegram reports and comparable history."""
import argparse
from collections import defaultdict
from datetime import datetime
import hashlib
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from urllib.parse import urlencode
import xml.etree.ElementTree as ET
import zipfile

from ci_common import SUITES, matrix, write_json

OUTCOME = {'passed': 'passed', 'failed': 'failed', 'error': 'failed', 'timeout': 'failed',
           'notexecuted': 'skipped', 'skipped': 'skipped', 'ignored': 'skipped', 'inconclusive': 'skipped',
           'notrunnable': 'other', 'aborted': 'other', 'passedbutrunaborted': 'other',
           'disconnected': 'other', 'warning': 'other', 'pending': 'other'}


def local(tag):
    return tag.rsplit('}', 1)[-1]


def elements(node, tag):
    return [x for x in node.iter() if local(x.tag) == tag]


def duration(value):
    match = re.fullmatch(r'(?:(\d+)\.)?(\d+):(\d+):(\d+(?:\.\d+)?)', value or '')
    if not match:
        return None
    days, hours, minutes, seconds = match.groups()
    return int(days or 0) * 86400 + int(hours) * 3600 + int(minutes) * 60 + float(seconds)


def stamp(value):
    try:
        dt = datetime.fromisoformat((value or '').replace('Z', '+00:00'))
        return dt.timestamp() if dt.tzinfo else None
    except ValueError:
        return None


def parse_trx(path, entry):
    root = ET.parse(path).getroot()
    if local(root.tag) != 'TestRun':
        raise ValueError('Not a TRX TestRun')
    definitions = {}
    for definition in elements(root, 'UnitTest'):
        methods = elements(definition, 'TestMethod')
        if methods:
            definitions[definition.get('id')] = methods[0].get('className', 'Unknown')
    rows, issues = [], []
    ids = set()
    for node in elements(root, 'UnitTestResult'):
        if len(elements(node, 'UnitTestResult')) > 1:
            continue  # Aggregate parents are not individual test executions.
        execution_id = node.get('executionId')
        if execution_id and execution_id in ids:
            issues.append('Duplicate executionId in TRX; counted once.')
            continue
        if execution_id:
            ids.add(execution_id)
        cls = definitions.get(node.get('testId'), 'Unknown')
        name = node.get('testName') or '(unnamed test)'
        status = OUTCOME.get(node.get('outcome', '').lower(), 'other')
        messages = elements(node, 'Message')
        rows.append({**entry, 'class': cls, 'name': name, 'status': status,
                     'duration': duration(node.get('duration')),
                     'error': ' '.join((messages[0].text or '').split())[:200] if messages else 'N/A'})
    counters = elements(root, 'Counters')
    if not counters:
        issues.append('No TRX counters.')
    elif counters[0].get('total') is not None:
        if int(counters[0].get('total')) != len(rows):
            issues.append('TRX counter total differs from individual results.')
    if not rows:
        issues.append('Zero recorded tests.')
    elif not any(r['status'] in ('passed', 'failed') for r in rows):
        issues.append('No executed tests in this suite.')
    summaries = elements(root, 'ResultSummary')
    if summaries and summaries[0].get('outcome', '').lower() in {'aborted', 'error', 'timeout', 'notrunnable', 'disconnected'}:
        issues.append('TRX run summary indicates an infrastructure/aborted run.')
    if any(r['status'] == 'other' for r in rows):
        issues.append('Unknown, aborted or unsupported outcomes; not counted as passed.')
    if any(r['class'] == 'Unknown' for r in rows):
        issues.append('Some class metadata unavailable.')
    times = elements(root, 'Times')
    span = (stamp(times[0].get('start')), stamp(times[0].get('finish'))) if times else (None, None)
    return rows, issues, span


def stats(rows):
    result = {key: sum(r['status'] == key for r in rows) for key in ('passed', 'failed', 'skipped', 'other')}
    result['total'] = len(rows)
    return result


def rate(s, key):
    return 100 * s[key] / s['total'] if s['total'] else None


def pct(value):
    return 'N/A' if value is None else f'{value:.1f}%'


def progress(s):
    if not s['total']:
        return 'N/A'
    # Largest remainder method: 10 segments; exact % stays separate.
    keys = ('passed', 'failed', 'skipped', 'other')
    quotas = [10 * s[k] / s['total'] for k in keys]
    segments = [int(x) for x in quotas]
    for i in sorted(range(4), key=lambda i: quotas[i] - segments[i], reverse=True)[:10 - sum(segments)]:
        segments[i] += 1
    return ''.join(symbol * n for symbol, n in zip(('🟩', '🟥', '🟨', '⬜'), segments)) + ' ' + pct(rate(s, 'passed'))


def cell(value):
    return str(value).replace('&', '&amp;').replace('<', '&lt;').replace('>', '&gt;').replace('|', '\\|').replace('\n', ' ').replace('\r', ' ')


def table_row(name, s):
    return '| ' + ' | '.join([cell(name), str(s['total'])] + [f"{s[k]} ({pct(rate(s, k))})" for k in ('passed', 'failed', 'skipped', 'other')]) + ' |'


def secs(value):
    return 'N/A' if value is None else f'{value:.2f} s'


def compact(name, s):
    return f"{name}: {s['passed']}/{s['failed']}/{s['skipped']}/{s['other']} / {s['total']} | {pct(rate(s, 'passed'))} / {pct(rate(s, 'failed'))} / {pct(rate(s, 'skipped'))}"


def signature(rows):
    # Include multiplicity for parameterized cases and cross-browser executions.
    identities = sorted((r['id'], r['class'], r['name']) for r in rows)
    return hashlib.sha256(json.dumps(identities, ensure_ascii=False).encode()).hexdigest()


def context_key():
    result = {key: os.environ.get(key, '') for key in ('GITHUB_REPOSITORY', 'GITHUB_REF', 'GITHUB_EVENT_NAME', 'CI_BROWSERS')}
    result['stage_url_hash'] = hashlib.sha256(os.environ.get('BASE_URL', '').encode()).hexdigest()
    return result


def gh(*args):
    return subprocess.check_output(['gh', *args], stderr=subprocess.DEVNULL, timeout=20)


def previous(current):
    """Find the most recent earlier completed run with a comparable, complete artifact."""
    if not current['complete'] or not os.environ.get('GH_TOKEN'):
        return None
    repo = os.environ['GITHUB_REPOSITORY']
    query = urlencode({'event': os.environ['GITHUB_EVENT_NAME'], 'branch': os.environ['CI_BRANCH'],
                       'status': 'completed', 'per_page': 30})
    try:
        data = json.loads(gh('api', f'repos/{repo}/actions/workflows/autotests.yml/runs?{query}'))
        candidates = sorted(data['workflow_runs'], key=lambda r: r['run_number'], reverse=True)
        for run in candidates[:15]:
            if run['run_number'] >= int(os.environ['GITHUB_RUN_NUMBER']):
                continue
            if (run.get('head_repository') or {}).get('full_name') != repo:
                continue
            artifacts = json.loads(gh('api', f"repos/{repo}/actions/runs/{run['id']}/artifacts?per_page=100"))['artifacts']
            name = f"ci-history-{run['run_attempt']}"
            artifact = next((a for a in artifacts if a['name'] == name and not a['expired'] and a['size_in_bytes'] < 1000000), None)
            if not artifact:
                continue
            raw = gh('api', f"repos/{repo}/actions/artifacts/{artifact['id']}/zip")
            with zipfile.ZipFile(io.BytesIO(raw)) as archive:
                info = archive.getinfo('history.json')
                if info.file_size > 100000:
                    continue
                old = json.loads(archive.read(info))
            if (old.get('complete') is True and old.get('schema') == current['schema']
                    and old.get('context') == current['context'] and old.get('signature') == current['signature']
                    and isinstance(old.get('pass_rate'), (int, float)) and 0 <= old['pass_rate'] <= 100):
                return old['pass_rate'], run['run_number']
    except (subprocess.SubprocessError, OSError, KeyError, ValueError, zipfile.BadZipFile):
        print('Historical comparison unavailable: API/artifact unavailable or invalid.')
    return None


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--input', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--no-history', action='store_true')
    args = parser.parse_args()
    rows, gaps, spans, suite_states = [], [], [], []
    hard_error = False
    for entry in matrix():
        folder = args.input / f"trx-{os.environ.get('GITHUB_RUN_ATTEMPT', '1')}-{entry['id']}"
        try:
            manifest = json.loads((folder / 'manifest.json').read_text(encoding='utf-8'))
            if any(manifest.get(k) != v for k, v in entry.items()):
                raise ValueError('Manifest mismatch')
            state = manifest['state']
            if state != 'reported':
                gaps.append(f"{entry['id']}: {manifest.get('reason', state)}")
                suite_states.append((entry['id'], state))
                hard_error |= state != 'restricted' or os.environ.get('CI_TRUSTED') == 'true'
                continue
            found, issues, span = parse_trx(folder / 'results.trx', entry)
            rows.extend(found)
            if all(x is not None for x in span) and span[1] >= span[0]:
                spans.append(span)
            if manifest.get('exit_code') != 0 and not any(r['status'] == 'failed' for r in found):
                issues.append('Nonzero test exit without recorded failures.')
            if manifest.get('exit_code') == 0 and any(r['status'] == 'failed' for r in found):
                issues.append('Failed test result with zero process exit.')
            if issues:
                gaps.extend(f"{entry['id']}: {issue}" for issue in issues)
                hard_error = True
            if any(r['status'] == 'failed' for r in found):
                hard_error = True
            suite_states.append((entry['id'], 'partial' if issues else 'reported'))
        except (OSError, ValueError, KeyError, ET.ParseError):
            gaps.append(f"{entry['id']}: missing/invalid manifest or TRX.")
            suite_states.append((entry['id'], 'missing/invalid'))
            hard_error = True
    total = stats(rows)
    complete = not gaps and total['total'] > 0
    status = 'INCOMPLETE' if not complete else ('FAILED' if total['failed'] else 'PASSED')
    if not complete and total['failed']:
        status += ' / FAILURES'
    current = {'schema': 1, 'complete': complete, 'context': context_key(), 'signature': signature(rows),
               'pass_rate': rate(total, 'passed'), 'run_id': os.environ.get('GITHUB_RUN_ID')}
    old = None if args.no_history else previous(current)
    if old:
        delta = current['pass_rate'] - old[0]
        trend = f"{pct(old[0])} → {pct(current['pass_rate'])} | {'↑' if delta > 0 else '↓' if delta < 0 else '→'} {abs(delta):.1f} pp (run #{old[1]})"
    else:
        trend = 'N/A — no comparable complete earlier run (same ref, event, environment and test identities).'
    executed = [r for r in rows if r['status'] in ('passed', 'failed')]
    timed = [r for r in executed if r['duration'] is not None]
    average = sum(r['duration'] for r in timed) / len(timed) if timed else None
    elapsed = max(s[1] for s in spans) - min(s[0] for s in spans) if spans and len(spans) == len([s for _, s in suite_states if s in ('reported', 'partial')]) else None
    slowest = sorted(timed, key=lambda r: r['duration'], reverse=True)[:5]
    failed = [r for r in rows if r['status'] == 'failed']
    repo = os.environ.get('GITHUB_REPOSITORY', 'local')
    branch = os.environ.get('CI_BRANCH', '')
    run_url = os.environ.get('GITHUB_SERVER_URL', 'https://github.com') + f"/{repo}/actions/runs/{os.environ.get('GITHUB_RUN_ID', '')}"
    pr = os.environ.get('CI_PR', '')
    header = '| Group | Total | Passed | Failed | Skipped | Other |\n|---|---:|---:|---:|---:|---:|'
    md = [f'# Autotest report — {status}', f'Repository: {cell(repo)} · Event: {cell(os.environ.get("GITHUB_EVENT_NAME", "local"))} · Branch: {cell(branch)}' + (f' · PR #{cell(pr)}' if pr else ''),
          progress(total), header, table_row('All recorded executions', total), '', f'Previous pass rate: {trend}',
          f'Elapsed test-run window (first TRX start → last finish): {secs(elapsed)}',
          f'Average executed test: {secs(average)} ({len(timed)}/{len(executed)} have duration)', '',
          '## Suite status', '| Suite | State |\n|---|---|']
    md += [f'| {cell(name)} | {cell(state)} |' for name, state in suite_states]
    tg = [f'{"✅" if status == "PASSED" else "⚠️" if not complete else "❌"} AUTOTESTS — {status}',
          repo, f'{os.environ.get("GITHUB_EVENT_NAME", "local")} · {branch}' + (f' · PR #{pr}' if pr else ''), progress(total),
          'Counts: passed/failed/skipped/other / total; rates: pass/fail/skip', compact('All', total), f'Trend: {trend}',
          f'Test window: {secs(elapsed)}; average: {secs(average)} ({len(timed)}/{len(executed)} timed)']
    groupings = [('Test type', lambda r: SUITES[r['suite']][0]), ('Browser (UI only)', lambda r: r['browser'] if r['browser'] != 'none' else None),
                 ('Logical group', lambda r: SUITES[r['suite']][1]), ('Test class', lambda r: r['class'])]
    for heading, key in groupings:
        buckets = defaultdict(list)
        for row in rows:
            if key(row) is not None:
                buckets[key(row)].append(row)
        md.extend(['', f'## {heading}', header])
        tg.append(f'\n{heading}:')
        for name, group in sorted(buckets.items()):
            md.append(table_row(name, stats(group)))
            tg.append(compact(name, stats(group)))
        if not buckets:
            md.append('| N/A | — | — | — | — | — |')
            tg.append('N/A')
    md.extend(['', '## Top 5 slowest executed tests', '| Test | Suite/browser | Duration |\n|---|---|---:|'])
    tg.append('\nTop 5 slowest:')
    for row in slowest:
        md.append(f'| {cell(row["name"])} | {cell(row["id"])} | {secs(row["duration"])} |')
        tg.append(f'{row["name"]} [{row["id"]}] — {secs(row["duration"])}')
    md.extend(['', '## Failed tests', '| Test | Suite/browser | Error (max 200 chars) |\n|---|---|---|'])
    tg.append('\nFailed tests:')
    for row in failed:
        md.append(f'| {cell(row["name"])} | {cell(row["id"])} | {cell(row["error"])} |')
        tg.append(f'{row["name"]} [{row["id"]}]: {row["error"]}')
    if not failed:
        md.append('| No recorded failures | — | — |')
        tg.append('No recorded failures')
    if gaps:
        md.extend(['', '## Coverage gaps / infrastructure', *[f'- {cell(gap)}' for gap in gaps]])
        tg.extend(['\nCoverage gaps:', *gaps])
    md.extend(['', 'Rates use all recorded executions (including skips/other). Browser runs are separate executions; missing suites are not counted as zero tests. Explicit tests are counted only if reported.', f'Run: {run_url}'])
    tg.append(run_url)
    args.output.mkdir(parents=True, exist_ok=True)
    markdown = '\n\n'.join(md[:3]) + '\n\n' + '\n'.join(md[3:]) + '\n'
    (args.output / 'summary.md').write_text(markdown, encoding='utf-8')
    (args.output / 'telegram.txt').write_text('\n'.join(tg), encoding='utf-8')
    write_json(args.output / 'history.json', current)
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a', encoding='utf-8') as file:
            file.write(markdown)
    print(f'{status}: {total}')
    return 1 if hard_error or not rows else 0


if __name__ == '__main__':
    sys.exit(main())
