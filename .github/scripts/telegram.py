import json
import os
from pathlib import Path
import urllib.error
import urllib.request

token = os.getenv('TELEGRAM_BOT_TOKEN')
chat = os.getenv('TELEGRAM_CHAT_ID')
if not token or not chat:
    raise SystemExit('Telegram secrets are missing; notification was not sent.')
summary = Path('telegram-summary.txt')
message = summary.read_text(encoding='utf-8') if summary.exists() else 'Звіт недоступний: помилка підготовки або формування звіту.'
repo = os.getenv('GITHUB_REPOSITORY', '')
run = os.getenv('GITHUB_RUN_ID', '')
event = os.getenv('GITHUB_EVENT_NAME', '')
branch = os.getenv('GITHUB_HEAD_REF') or os.getenv('GITHUB_REF_NAME', '')
pr = ''
try:
    with open(os.environ['GITHUB_EVENT_PATH'], encoding='utf-8') as f:
        number = json.load(f).get('number')
        pr = f' | PR #{number}' if number else ''
except (OSError, KeyError, ValueError):
    pass
message = f'{repo}\n{event} | {branch}{pr}\n{message}\nhttps://github.com/{repo}/actions/runs/{run}'
payload = json.dumps({'chat_id': chat, 'text': message}, ensure_ascii=False).encode('utf-8')
request = urllib.request.Request(f'https://api.telegram.org/bot{token}/sendMessage', data=payload, headers={'Content-Type': 'application/json'})
try:
    with urllib.request.urlopen(request, timeout=20) as response:
        result = json.load(response)
        if not result.get('ok'):
            raise SystemExit('Telegram rejected the notification.')
except (urllib.error.URLError, OSError, ValueError):
    raise SystemExit('Telegram notification failed; check connectivity, token and chat access.')
