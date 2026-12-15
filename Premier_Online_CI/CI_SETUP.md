# Premier_Online — CI setup

## Що додано

- `.github/workflows/autotests.yml`: GitHub Actions на `push`, `pull_request`, `workflow_dispatch`.
- `.github/scripts/ci_common.py`: матриця груп/браузерів та спільні параметри.
- `.github/scripts/run_suite.py`: запуск `dotnet test`, перевірка конфігурації, зведення TRX без stdout/stack traces/вкладень.
- `.github/scripts/trx_report.py`: агрегування, Markdown, Telegram, історія порівнянь.
- `.github/scripts/test_ci_scripts.py`: автономні тести скриптів.

Архів містить лише нові файли CI, не весь репозиторій. Код C# та поточні тестові сценарії не змінено.

## 1. Додайте файли до репозиторію

Розпакуйте архів у корінь локального репозиторію `Premier_Online` (поруч із `TestProject.csproj`). На macOS команда `unzip` зручна, оскільки `.github` є прихованою папкою.

```bash
cd /path/to/Premier_Online
unzip -o ~/Downloads/Premier_Online_CI.zip -d .
git status
```

Не завантажуйте `.env`, `.env.*`, `testcredentials.json` або токени в GitHub. Перевірте, що ці файли не відстежуються Git. Рекомендовано використовувати приватний репозиторій для тестів з авторизацією та синтетичними тестовими даними.

## 2. Налаштуйте GitHub Actions Variables

Відкрийте Settings → Secrets and variables → Actions → Variables → New repository variable.

| Variable | Value | Required |
|---|---|---|
| `PREMIER_STAGE_URL` | Реальна HTTPS-адреса окремого тестового середовища Premier Online | Так, для Premier UI |
| `CI_WORDPRESS_ENABLED` | `true`, тільки після підтвердження дозволу CI змінювати dev WordPress | Так, для API |
| `CI_BROWSERS` | `chromium` або `chromium firefox webkit` (через пробіл) | Ні, Chromium за замовчуванням |

**Блокер stage:** поточний `Config/environments.json` містить лише production-хости також у `AllowedHosts.stage`. Замість них додайте фактичний дозволений stage-хост (тільки hostname, без `https://`, шляху чи порту). Збережіть `ProductionHosts` та `AllowedHosts.prod` без змін. Не використовуйте production-хост під назвою stage. Workflow передає `TEST_ENV=stage` та `ALLOW_PRODUCTION_TESTS=false`.

API-тести використовують URL, який уже зафіксований у `Tests/ApiTestBase.cs`: `https://dev.emeli.in.ua/wp-json/wp/v2/`. CRUD та інші API-тести створюють, оновлюють і видаляють записи. Перед `CI_WORDPRESS_ENABLED=true` перевірте, що це дозволений тестовий стенд і окремий обмежений тестовий акаунт. API jobs серіалізуються між запусками, до 100 очікувань через `concurrency.queue: max`; це не захищає від сторонніх запусків поза цим workflow.

## 3. Налаштуйте GitHub Actions Secrets

Settings → Secrets and variables → Actions → Secrets → New repository secret.

| Secret | Description |
|---|---|
| `TEST_USER_EMAIL` | Окремий тестовий акаунт Premier на stage |
| `TEST_USER_PASSWORD` | Пароль цього акаунта |
| `WP_USER` | Логін окремого WordPress dev-акаунта |
| `WP_APP_PASSWORD` | WordPress Application Password |
| `TELEGRAM_BOT_TOKEN` | Токен Telegram-бота |
| `TELEGRAM_CHAT_ID` | ID приватного чату/групи |

### Telegram

1. В офіційному боті `@BotFather` виконайте `/newbot` і пройдіть налаштування.
2. Додайте токен до `TELEGRAM_BOT_TOKEN` в GitHub Secrets. Не публікуйте його в чаті, коді, URL у браузері або shell history.
3. Відкрийте створеного бота, натисніть Start та надішліть йому повідомлення. Для групи додайте бота, надайте право надсилати повідомлення і надішліть йому команду.
4. Отримайте ID чату локально через Bot API `getUpdates`. Безпечніший приклад (токен вводиться приховано, не в командному рядку):

```bash
python3 - <<'PY'
import getpass, json, urllib.request
bot = getpass.getpass('Bot token: ')
try:
    with urllib.request.urlopen('https://api.telegram.org/bot' + bot + '/getUpdates', timeout=15) as res:
        data = json.load(res)
    for update in data.get('result', []):
        msg = update.get('message', {}) or update.get('channel_post', {})
        if msg.get('chat'):
            print(msg['chat']['id'], msg['chat'].get('title', msg['chat'].get('type', '')))
except Exception:
    print('Could not retrieve updates; check token and webhook configuration.')
PY
```

5. Скопіюйте ID потрібного чату (для групи може бути від'ємним) у `TELEGRAM_CHAT_ID`. Якщо `getUpdates` порожній, надішліть ще одне повідомлення. Якщо бот працює через webhook, використовуйте окремого бота або наявний механізм отримання chat ID, не вимикаючи чужий webhook.

## 4. Commit та запуск

```bash
git add .github CI_SETUP.md Config/environments.json
git commit -m "Add GitHub Actions CI and TRX reporting"
git push
```

Перший `push` уже запустить workflow. Після появи workflow у default branch також доступний Actions → Autotests CI → Run workflow. Для тесту pull request відкрийте PR із окремої гілки. Пуш у гілку відкритого PR може створити два окремі прогони: push і PR — це свідомо збережено. Якщо потрібна повторна перевірка після помилки, використовуйте **Re-run all jobs**: artifacts розділені за номером спроби, тому повторний запуск лише failed jobs може дати неповний звіт.

Для блокування merge, за бажанням, додайте `Aggregate test report` як required status check у branch protection/ruleset. Fork/Dependabot PR обмежені Unit/DemoQA без секретів; у таких випадках звіт навмисно неповний, а report job може бути зеленим за успіху доступних тестів. Якщо повний прогін обов'язковий перед merge, потрібна окрема політика перевірки довіреним розробником. Не надавайте секрети неперевіреному коду форка. Секрети доступні коду з довірених гілок цього репозиторію; обмежте право push і використовуйте окремі тестові акаунти.

## 5. Що буде у звіті

- `passed`, `failed`, `skipped`, `other`, `total` та відсотки від загальної кількості записаних результатів (1 знак).
- Тип (UI/API/Unit), браузер UI, логічна група (`DemoQaTests`, `Tests`, `WorldPressApi`) і фактичний C# class із TRX. У наданому архіві всі C# тести фізично в `Tests/`; наведені назви — логічні групи, не нові директорії.
- 10-сегментний бар: зелений — passed, червоний — failed, жовтий — skipped, білий — інші. Сегменти округлюються методом найбільших залишків; точний відсоток окремо.
- Тривалість від початку першого TRX до завершення останнього (включає можливі проміжки/очікування між тестовими jobs, не весь час workflow), середня тривалість виконаного тесту за доступними duration, топ-5.
- Помилки з максимум 200 символами; невідомі/перервані результати окремо, а не passed. `NotExecuted`, `Skipped`, `Ignored`, `Inconclusive` згруповано як skipped; `Error`/`Timeout` як failed; інші/невідомі як other. `Explicit` враховується лише якщо NUnit повідомив відповідний результат; навмисно не активується автоматично.
- Історія: до 30 днів, найближчий із до 15 попередніх завершених run із тією ж гілкою/PR, подією, stage URL, набором браузерів і ідентичним складом записаних тестів. Порівняння з неповним звітом не виконується; failed test run може бути коректним еталоном, якщо TRX повний. Усі повтори різних браузерів — окремі виконання. Дедуплікація executionId у межах файлу; автоматичних retries не додано.
- Повний Markdown доступний на сторінці Actions → run → Summary (через `GITHUB_STEP_SUMMARY`), а також в artifacts. Telegram отримує той самий звіт, якщо він поміщається; якщо ні — стислий підсумок та посилання. Невдала доставка відображається окремим job і не переписує статус tests.

TRX artifacts містять мінімальні поля для статистики та короткі помилки, без stdout, stack trace, скриншотів і вкладень. Маскування відомих секретів і типових шаблонів не гарантує відсутності всіх чутливих даних; перевіряйте зміст перед публікацією. Allure-скриншоти можуть містити дані з форм/профілю, тому не публікуються автоматично. Для повного приватного Allure-звіту можна окремо додати контрольований upload після перевірки політики даних.

## 6. Перевірки

Автономні тести Python можна запустити локально без мережі/секретів:

```bash
python3 .github/scripts/test_ci_scripts.py -v
```

Локальна перевірка пакета: вісім синтетичних тестів скриптів та парсинг структури YAML. Не було реального GitHub Actions run, відправлення Telegram, перевірки GitHub API або .NET збірки, тому що середовище не має `dotnet` і реальних секретів. Перевірте на GitHub поведінку NUnit/TRX, доступність NuGet-версій, браузерів, облікових даних, stage та WordPress. Підготовлений workflow не розгортає застосунок (CI, не CD).

Документація:
- https://playwright.dev/dotnet/docs/running-tests
- https://playwright.dev/dotnet/docs/browsers
- https://docs.github.com/en/actions/tutorials/build-and-test-code/net
- https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/control-workflow-concurrency
