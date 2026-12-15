import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import urllib.request
import xml.etree.ElementTree as ET
import zipfile
from io import BytesIO

SPECS = {"premier": ("UI Premier Online", "Chromium"), "demoqa": ("UI DemoQA", "Chromium"), "api": ("WordPress API", None), "unit": ("Configuration unit", None)}
NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def duration(value):
    if not value:
        return None
    try:
        days, time = value.split('.', 1) if re.match(r'^\d+\.\d{2}:', value) else ('0', value)
        hours, minutes, seconds = time.split(':')
        return int(days) * 86400 + int(hours) * 3600 + int(minutes) * 60 + float(seconds)
    except (ValueError, TypeError):
        return None


def parse(path, group):
    root = ET.parse(path).getroot()
    defs = {}
    for node in root.findall('.//t:UnitTest', NS):
        method = node.find('t:TestMethod', NS)
        defs[node.get('id')] = method.get('className', 'Н/Д').split(',')[0] if method is not None else 'Н/Д'
    rows = []
    for node in root.findall('./t:Results/t:UnitTestResult', NS):
        outcome = node.get('outcome', '')
        state = {'Passed': 'passed', 'Failed': 'failed', 'NotExecuted': 'skipped'}.get(outcome, 'unknown')
        error = node.findtext('./t:Output/t:ErrorInfo/t:Message', '', NS)
        rows.append({'name': node.get('testName', 'Н/Д'), 'class': defs.get(node.get('testId'), 'Н/Д'),
                     'state': state, 'duration': duration(node.get('duration')), 'error': error, 'group': group})
    times = root.find('./t:Times', NS)
    return rows, (times.get('start'), times.get('finish')) if times is not None else (None, None)


def counts(rows):
    return [sum(r['state'] == s for r in rows) for s in ('passed', 'failed', 'skipped', 'unknown')] + [len(rows)]


def pct(n, total):
    return f'{n * 100 / total:.1f}%' if total else 'Н/Д'


def line(label, rows):
    p, f, s, u, n = counts(rows)
    return f'| {clean(label)} | {p} ({pct(p,n)}) | {f} ({pct(f,n)}) | {s} ({pct(s,n)}) | {u} | {n} |'


def clean(s):
    return str(s).replace('|', '\\|').replace('\n', ' ').replace('\r', ' ')


def github_get(url):
    req = urllib.request.Request(url, headers={'Authorization': 'Bearer ' + os.environ['GH_TOKEN'], 'Accept': 'application/vnd.github+json', 'User-Agent': 'trx-report'})
    with urllib.request.urlopen(req, timeout=15) as response:
        return response.read()


def previous(signature):
    repo, run = os.environ.get('GITHUB_REPOSITORY'), os.environ.get('GITHUB_RUN_ID')
    event, branch = os.environ.get('GITHUB_EVENT_NAME'), os.environ.get('GITHUB_HEAD_REF') or os.environ.get('GITHUB_REF_NAME')
    if not all((repo, run, event, branch, os.environ.get('GH_TOKEN'))):
        return None
    base = f'https://api.github.com/repos/{repo}'
    try:
        runs = json.loads(github_get(base + '/actions/runs?per_page=100'))['workflow_runs']
        for item in runs:
            if str(item['id']) == run or item.get('event') != event or item.get('head_branch') != branch or item.get('status') != 'completed' or item.get('name') != os.environ.get('GITHUB_WORKFLOW'):
                continue
            artifacts = json.loads(github_get(base + f"/actions/runs/{item['id']}/artifacts"))['artifacts']
            artifact = next((a for a in artifacts if a['name'] == 'test-results' and not a['expired']), None)
            if not artifact:
                continue
            with zipfile.ZipFile(BytesIO(github_get(artifact['archive_download_url']))) as z:
                name = next((n for n in z.namelist() if n.endswith('baseline.json')), None)
                data = json.loads(z.read(name)) if name else {}
            if data.get('signature') == signature:
                return data['pass_rate']
    except (OSError, ValueError, KeyError, zipfile.BadZipFile):
        return None
    return None


def main():
    all_rows, issues, dates = [], [], []
    for group in SPECS:
        path = Path('results') / group / (group + '.trx')
        try:
            rows, times = parse(path, group)
            all_rows.extend(rows)
            dates.extend(x for x in times if x)
            if not rows:
                issues.append(f'{group}: немає результатів тестів')
        except (OSError, ET.ParseError):
            issues.append(f'{group}: TRX відсутній або пошкоджений')
        outcome = os.getenv(group.upper() + '_OUTCOME')
        if outcome not in ('success', 'failure'):
            issues.append(f'{group}: запуск не завершився звичайним чином')
        elif outcome == 'failure' and not any(r['group'] == group and r['state'] == 'failed' for r in all_rows):
            issues.append(f'{group}: команда тестування завершилась помилкою, але у TRX немає Failed-тестів')
    p, f, s, u, n = counts(all_rows)
    if u:
        issues.append(f'Невідомих статусів: {u}; вони не зараховані до успішних')
    header = '| Група | Успішні | Неуспішні | Пропущені | Невідомі | Всього |\n|---|---:|---:|---:|---:|---:|'
    lines = ['# Звіт автотестів', '', '**Статус: ' + ('неповний' if issues else ('є помилки' if f else 'результати зібрано')) + '**', '', header, line('Загалом', all_rows)]
    for group, (title, _) in SPECS.items():
        lines.append(line(title, [r for r in all_rows if r['group'] == group]))
    lines += [line('UI разом', [r for r in all_rows if r['group'] in ('premier', 'demoqa')]), line('API разом', [r for r in all_rows if r['group'] == 'api']), line('Chromium (UI)', [r for r in all_rows if r['group'] in ('premier', 'demoqa')]), '', '## Класи', '', header]
    for name in sorted({r['class'] for r in all_rows}):
        lines.append(line(name, [r for r in all_rows if r['class'] == name]))
    if n:
        blocks = int(p / n * 10 + 0.5)
        lines += ['', f"{'🟩' * blocks}{'🟥' * (10-blocks)} {pct(p,n)}", '', 'Сегменти округлено до найближчого цілого; червоне включає всі неуспішні, пропущені й невідомі результати.']
    timed = [r for r in all_rows if r['duration'] is not None]
    lines += ['', f"Середня тривалість тесту: {sum(r['duration'] for r in timed)/len(timed):.2f} с (за {len(timed)} тестами з доступною тривалістю)." if timed else 'Середня тривалість: Н/Д.']
    try:
        parsed = [dt.datetime.fromisoformat(x.replace('Z', '+00:00')) for x in dates]
        elapsed = (max(parsed) - min(parsed)).total_seconds()
        lines.append(f'Час між початком першого та завершенням останнього TRX: {elapsed:.2f} с; це не повний час workflow.')
    except (ValueError, TypeError):
        lines.append('Тривалість прогону: Н/Д.')
    lines += ['', '## П’ять найповільніших']
    lines += [f"- {clean(r['name'])}: {r['duration']:.2f} с" for r in sorted(timed, key=lambda r: r['duration'], reverse=True)[:5]] or ['Н/Д']
    lines += ['', '## Неуспішні тести']
    # Error messages may contain credentials or personal data; keep them out of public summaries.
    lines += [f"- {clean(r['name'])}: текст помилки не публікується; див. TRX з урахуванням чутливих даних." for r in all_rows if r['state'] == 'failed'] or ['Немає за доступними звітами.']
    signature = hashlib.sha256(json.dumps(sorted((r['group'], r['class'], r['name']) for r in all_rows), ensure_ascii=False).encode()).hexdigest()
    old = previous(signature) if not issues and n else None
    if old is not None:
        delta = p * 100 / n - old
        lines += ['', f"Попередній pass rate: {old:.1f}%; зміна: {'↑' if delta > 0 else '↓' if delta < 0 else '→'} {abs(delta):.1f} п.п."]
    else:
        lines += ['', 'Порівняння недоступне: не знайдено доступного зіставного повного запуску.']
    if not issues and n:
        Path('baseline.json').write_text(json.dumps({'signature': signature, 'pass_rate': p * 100 / n}), encoding='utf-8')
    lines += ['', '## Обмеження'] + ([f'- {i}' for i in issues] if issues else ['- Порівняння враховує тип події, гілку та склад тестів; браузер лише Chromium.'])
    text = '\n'.join(lines) + '\n'
    Path('report.md').write_text(text, encoding='utf-8')
    if os.getenv('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a', encoding='utf-8') as out:
            out.write(text)
    segments = ('🟩' * int(p / n * 10 + 0.5) + '🟥' * (10 - int(p / n * 10 + 0.5))) if n else 'Н/Д'
    group_text = []
    for group, (title, _) in SPECS.items():
        gp, gf, gs, gu, gn = counts([r for r in all_rows if r['group'] == group])
        group_text.append(f'{title}: {gp}/{gf}/{gs}/{gu}/{gn} (pass {pct(gp, gn)})')
    Path('telegram-summary.txt').write_text(f"{'НЕПОВНИЙ ЗВІТ' if issues else 'ТЕСТИ: ' + ('ПОМИЛКА' if f else 'ЗАВЕРШЕНО')}\nPassed/failed/skipped/unknown/total: {p}/{f}/{s}/{u}/{n}\nPass {pct(p,n)}, fail {pct(f,n)}, skip {pct(s,n)}\n{segments}\n" + '\n'.join(group_text) + '\n' + ('Порівняння недоступне' if old is None else f'Зміна pass rate: {p*100/n-old:+.1f} п.п.'), encoding='utf-8')
    print(f'TRX report: total={n}, passed={p}, failed={f}, skipped={s}, unknown={u}')
    print('Report files created: report.md, telegram-summary.txt')
    for issue in issues:
        print(f'Report issue: {issue}')
    if issues or not n:
        print('Report is incomplete. See report.md for details.')
        raise SystemExit(1)
    print('Report generated successfully. Test failures are handled by the final workflow step.')


if __name__ == '__main__':
    main()
