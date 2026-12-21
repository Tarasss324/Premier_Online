# Multi-site automation tests

.NET 10, NUnit, Playwright; спільний запуск через готові профілі.

```sh
dotnet restore TestProject.csproj
dotnet restore tools/TestReporting.Tests/TestReporting.Tests.csproj
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile Unit
```

Unit не потребує браузера або секретів сайтів. Для UI після build встановіть потрібний браузер:

```sh
pwsh bin/Debug/net10.0/playwright.ps1 install chromium
```

Профілі: **Unit** (default), **WordPress-All**, **DemoQA-All**, **Finmore-All**, **Finmore-Smoke**, **Finmore-UI**, **Finmore-E2E**. Повний контракт, credentials та поточні обмеження: [run-profiles.md](docs/architecture/run-profiles.md).

Premier-тести й захист host/environment збережені в коді. Premier STAGE/PROD та загальний All не пропонуються в готових профілях до готовності відповідних середовищ. Історичні результати Premier: [premier-current-env-2026-12-20.md](docs/verification/premier-current-env-2026-12-20.md).

## WordPress API tests

API-тести для `https://dev.emeli.in.ua/wp-json/wp/v2/` читають облікові дані
зі змінних процесу або з `.env` у корені проєкту:

```dotenv
WP_USER=your-wordpress-username
WP_APP_PASSWORD="your-wordpress-application-password"
```

Потрібен Application Password, створений у профілі WordPress. Змінні процесу
мають пріоритет над `.env`. Якщо логін або пароль відсутні чи порожні,
тести завершуються помилкою конфігурації до створення API-контекстів.
Для API-тестів не потрібні `TEST_ENV`, `BASE_URL` та облікові дані Premier Online.

```sh
dotnet test --filter 'FullyQualifiedName~CrudTests|FullyQualifiedName~ValidationTests|FullyQualifiedName~PerformanceTests'
```

## DemoQA Practice Form

Окремий набір тестів для https://demoqa.com/automation-practice-form:

```sh
dotnet test --filter TestCategory=DemoQA
```

Ці тести відкривають DemoQA напряму. Команда вище запускає їх без налаштування
середовища Premier Online.

`PracticeFormComponent` містить локатори, `PracticeFormPage` — відкриття та заповнення,
`PracticeFormData` — синтетичні дані, `PracticeFormTests` — 15 тестових випадків:
повне заповнення з картинкою та перевіркою всіх значень у модальному вікні,
мінімальне заповнення для трьох варіантів статі, пропуск кожного обов’язкового поля,
невалідні email і телефон, залежність міста від штату. Кліки й введення тексту
виконуються через `Clicker`. Для нативних списків календаря та завантаження
файлу використовуються API Playwright.

Додатковий `ClosingSubmissionResultResetsForm` позначено `Explicit`: під час перевірки
DemoQA кнопка `Close` залишала модальне вікно відкритим через JavaScript-помилку
`TypeError: Lr.findDOMNode is not a function`. Це окремий тест для
відтворення дефекту, який можна запустити явно:

```sh
dotnet test --filter Name=ClosingSubmissionResultResetsForm
```

## Конфігураційні тести

Перевірка конфігурації без браузера та мережі:

```sh
dotnet test --filter TestCategory=Unit
```

Структура:

- `Components/` — локатори, перевірки готовності й дії шапки та форм.
- `Pages/` — відкриття сторінок і компонування компонентів.
- `Tests/` — сценарії та перевірки результатів.
- `Config/` — завантаження `.env` та перевірка середовища.
- `TestData/` — тестові дані й завантаження облікових даних.

## HTML-звіт автотестів

Для локальної генерації звіту достатньо .NET SDK 10. Запустіть конфігураційні тести з TRX-репортером, а потім виконайте команду генерації. Вона працює й після невдалого прогону.

```sh
dotnet test --filter TestCategory=Unit --logger 'trx;LogFileName=unit.trx' --results-directory results/unit
dotnet run --project tools/TestReporting/TestReporting.csproj -- generate --groups unit
```

Відкрийте `test-report/index.html` у браузері. Пошук, фільтр статусів і поділ на сторінки працюють із локального файла. Параметр URL `?status=failures` відкриває результати з фільтром неуспішних і перерваних тестів. Для інших груп використовуйте команди з workflow та передайте потрібні групи через `--groups premier demoqa api unit`. За замовчуванням репортер очікує `results/<група>/<група>.trx` для всіх чотирьох груп. Параметри `--results` та `--output` задають інші каталоги. Репортер записує HTML, Markdown і `telegram-summary.json` також для неповних прогонів. Для неповних прогонів і запусків із нулем тестів команда повертає код 1.

```sh
dotnet test tools/TestReporting.Tests/TestReporting.Tests.csproj
```

### GitHub Actions і готові профілі

**Actions → Автотести → Run workflow → main → profile**. Виберіть готовий профіль, browser і workers; Telegram-сповіщення виконується автоматично. Default — Unit. Окремих target/suite/environment та operations/production checkbox більше немає.

Профілі визначено у [Config/run-profiles.json](Config/run-profiles.json), цільові URL й категорії — у [Config/sites.json](Config/sites.json). Малий job `prepare` без секретів визначає профіль і GitHub Environment, після чого `tests` виконує ранню перевірку тільки потрібних credentials, build/test/report. Unit використовує GitHub Environment CI, site-профілі — існуючий STAGE для scope секретів. Фактичні цілі: WordPress DEV, DemoQA/Finmore DEMO. Назва GitHub Environment не перенаправляє сайт.

PR виконує спільні Unit, push main — Unit + гостьовий AUTH-019. Автоматичні профілі не використовують site secrets. Reporter tests запускаються окремо один раз у кожному прогоні; вони включені у фактичний summary. WordPress/Unit не встановлюють браузер. Погоджені owned-data операції WordPress прив’язані до конкретного dev URL у профілі; повторного прапорця немає.

Локально працює той самий resolver:

```powershell
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile Finmore-E2E -PlanOnly
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile Unit
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile DemoQA-All -Browser chromium
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile WordPress-All
```

Старі параметри `-Target/-Suite/-Environment/-AllowOperations/-AllowProduction` відхиляються, не перетворюються мовчки на інший запуск. Для використання готових збірок є `-NoBuild`. Кожен повтор має окремі каталоги `results/local/<run>-<profile>-<browser>/raw` і `report`; локальний runner не надсилає Telegram. Сирі logs/стан браузера автоматично не публікуються. Формат HTML і Telegram збережено; HTML додатково показує профіль.

Необхідні Secrets/Variables залежать від профілю: WordPress — WP_USER/WP_APP_PASSWORD; Finmore — FINMORE_USER_EMAIL/FINMORE_USER_PASSWORD та FINMORE_ABSENT_EMAIL для All/UI; DemoQA/Unit не потребують site credentials. Telegram використовує чинні TELEGRAM_BOT_TOKEN/TELEGRAM_CHAT_ID. Збережіть GitHub Environment approvals та права доступу. Фактична доступність сайтів/правильність credentials і продуктові assertions перевіряються окремо від коректності профілю.

### HTML-звіт та діагностика CI

Для всіх профілів ранній збій credentials/connectivity/SDK/build/browser також формує HTML і summary без SDK/TRX. Такий звіт явно позначає, що тести не запускалися, і містить лише безпечну причину. Upload перевіряє наявність файлів; Telegram показує reason/key names, а primary failure зберігається. [Перевірки та налаштування credentials](docs/verification/early-failures-2026-12-21.md).


Сирий стандартний TRX є джерелом фактичних outcomes, тривалостей та лічильників. Команда наявного репортера `workflow-report RAW_PATH OUTPUT_PATH` формує summary та автономний **index.html** із результатів очищених стандартних TRX. З публікаційних копій вилучені Output/ErrorInfo, screenshots/attachments, значення аргументів, machine/user paths; ID, outcomes, timings та counters зберігаються. Службові назви варіантів нормалізовано. Це не приховує падіння тестів.

Артефакт `html-report-<run>-<attempt>-<job>-<profile>-<browser>` містить `index.html`. Завантажте ZIP у розділі Artifacts запуску, розпакуйте й відкрийте `index.html` у браузері. Усі стилі та скрипти вбудовані; сервер не потрібен. Окремий `summary-...` містить Markdown і `telegram-summary.json`. Зберігання — 14 днів у межах repository policy. Завантаження потребує відповідних прав GitHub; посилання перестає діяти після видалення/expiry. Після failure виконується `always()` upload; cancellation/втрата runner можуть не дати його завершити.

Raw console та failure snapshots залишаються у тимчасовому каталозі runner і не друкуються/не завантажуються: вони можуть містити введені значення. У цьому етапі нові traces чи screenshots не ввімкнено. Початковий exit code тестів зберігається; жодні репорти чи сповіщення не перетворюють failed job на success. Немає TRX або виконано 0 тестів — це помилка звіту, не успіх.

### Telegram у новому CI-профілі

Workflow задає `REPORT_PROFILE=trx`: точний шаблон Framework Architect v1.1 із SUCCESS/WARNING/FAILED/CANCELLED, п’ятьма лічильниками, 10 сегментами, датою Europe/Kyiv та фактичними UI/API/E2E/Unit. Тестові помилки, build/runner/report/upload failure і cancellation не приховуються. Якщо adapter позначає NUnit Ignore/Explicit як NotExecuted, це явно пояснюється без вигаданого розподілу.

Дві URL-кнопки в окремих рядках: **📥 Download Report** → реальний HTML artifact-url, **🔗 GitHub Actions** → run URL. Без артефакту — **Report unavailable**, без фальшивого download URL. Окремий Telegram job з `if: always()` намагається надіслати одне повідомлення після кожного запуску: manual, push або PR, незалежно від гілки, actor і результату тестів. Перемикач `send_telegram` видалено. Репортер checkout виконується з default branch; PR/source-branch код та artifacts не виконуються з Telegram-секретами. Відсутні Telegram secrets або помилка доставки позначають окрему помилку job.

Локальний перегляд без надсилання:

```sh
REPORT_PROFILE=trx TELEGRAM_SUMMARY_PATH=path/to/telegram-summary.json \
  dotnet run --project tools/TestReporting/TestReporting.csproj -- telegram --dry-run
```

Без реальних GitHub run/artifact metadata preview не вигадує посилання. Живий workflow чи sendMessage агент автоматично не запускає.

### Наявний HTML/Pages — необов’язкова локальна можливість

Попередні `generate`, `publish` та legacy Telegram formatter збережено для сумісності; локальна генерація HTML з попереднього розділу працює як раніше. Workflow генерує автономний HTML для завантаження та не виконує Pages publication; `PUBLISH_TEST_REPORTS` більше не вмикає автоматичну публікацію в ньому. Новий HTML-сервер не додавався. Виклик `publish` потребує окремого дозволу й налаштування TEST_REPORTS_REPOSITORY/TEST_REPORTS_PAGES_TOKEN, як і раніше.

Докази локальної перевірки та відомі обмеження: [workflow-update.md](docs/architecture/workflow-update.md).

## AI Infrastructure і спільний Quality Gate

Глобальні правила — [AGENTS.md](AGENTS.md), навігація — [Project Map](docs/project-map.md), погодження — [Decision Memory](docs/decisions.md). Functional Memory лишається у docs/analysis; нові копії вимог не створюються. Збережено NUnit/PageTest і **HTML/Telegram reporting**.

```sh
scripts/quality-gate.sh --phase build
scripts/quality-gate.sh --mode STANDARD --allow-tests
scripts/quality-gate.sh --allow-tests --filter 'FullyQualifiedName~ConfigurationTests'
python3 scripts/test-quality-gate.py
```

Потрібні Bash, PowerShell 7, .NET 10 і Git. За замовчуванням Unit; без --allow-tests виконання тестів BLOCKED. Зовнішні профілі потребують погодженого запуску, WordPress/Finmore також --allow-operations. Поточний workflow використовує gate для build/test, зберігаючи profile/browser/workers, preflight, HTML/summary і Telegram. Reporter tests виконуються gate один раз; legacy runner лишається доступним.

[Контракт gate](docs/architecture/quality-gate.md): JSON/summary і окремі локальні logs/TRX, статуси Q1–Q7, exit codes та часткові phases. Автоматизований Passing не означає погодження ручного coverage/stability/review. [Benchmark-план](docs/architecture/ai-infrastructure-benchmark.md) ще не є виміряною економією.

Усі профілі з `Config/run-profiles.json` дозволено запускати вручну також із feature-гілок. Site-профілі проходять той самий credentials/connectivity preflight й отримують лише потрібні secrets із відповідного GitHub Environment; Unit не отримує site secrets. Налаштовані GitHub Environment approvals/branch rules продовжують діяти. Telegram job запускається для всіх гілок і результатів; потрібні доступні Telegram secrets, runner і репортер. Fork/Dependabot PR можуть не отримати repository secrets від GitHub: це явна помилка доставки, не мовчазний пропуск job.
