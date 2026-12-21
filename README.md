# Premier Online UI tests

Потрібні .NET SDK 10 та Chromium для Playwright.

```sh
dotnet restore
dotnet build
pwsh bin/Debug/net10.0/playwright.ps1 install chromium
```

Якщо PowerShell не встановлений, браузер можна встановити драйвером, який постачається з Playwright:

```sh
bin/Debug/net10.0/.playwright/node/darwin-arm64/node bin/Debug/net10.0/.playwright/package/cli.js install chromium
```

Запуск на prod:

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test
```

Щоб запустити лише UI-тести Premier Online, без WordPress API та DemoQA:

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test \
  --filter 'FullyQualifiedName~HomePageTests|FullyQualifiedName~HeaderTests|FullyQualifiedName~SignInTests|FullyQualifiedName~RegistrationTests'
```

Локатори шапки й форм використовують поточні ролі елементів та атрибути `name`.
Ratings відкриває `/event-ratings`, а Help — чат підтримки; тест чекає відкриття
віджета Freshchat. Після успішного входу також допускається вікно
`Event Email Address Required`, якщо тестовий акаунт потребує доповнення профілю.

Сценарій `RegistrationSucceedsWithValidData` має атрибут `Explicit`: prod відхиляє автоматичну реєстрацію через reCAPTCHA. Перевірки заповнення форми та різних паролів запускаються у звичайному прогоні. Для повної реєстрації потрібне середовище з тестовими ключами reCAPTCHA; після його налаштування цей сценарій можна запустити окремо через `--filter Name=RegistrationSucceedsWithValidData`.

Адреса та облікові дані беруться з `.env.prod` у корені проєкту:

```dotenv
BASE_URL=https://www.premieronline.com
TEST_USER_EMAIL=your-test-account@example.com
TEST_USER_PASSWORD=your-test-password
```

Змінні процесу мають пріоритет над `.env.prod`. Без облікових даних пропускається лише тест успішного входу; також підтримується `testcredentials.json` з полями `email` та `password`. Обидва файли з секретами ігноруються Git.

Для stage вкажіть його окремий хост у `Config/environments.json`, URL у `.env.stage` та запустіть `TEST_ENV=stage dotnet test`. Для local підтримуються localhost, 127.0.0.1 та ::1. Prod URL не можна використовувати під назвою stage або local.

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

### GitHub Actions і Telegram

[Workflow](.github/workflows/tests.yml) оновлено для VSTest/TRX. Параметри й перевірку політики виконує [Invoke-Tests.ps1](tools/ci/Invoke-Tests.ps1). Секрети не передаються PR-коду.

- **PR:** build, конфігураційні Unit та локальні тести репортера; без звернення до Premier/WordPress і без Telegram.
- **Push до main:** ті самі перевірки плюс гостьовий Finmore Smoke `AUTH-019`, без submit, входу чи секретів.
- **Ручний запуск:** лише default branch; `target=All/Premier/WordPress/DemoQA/Finmore`, `environment=STAGE/PROD`, `browser=chromium/firefox/webkit`, `suite=All/Smoke/Regression/UI/API/E2E/Unit`, `workers=1/2/4`. Прапорець `send_telegram=true` увімкнений за замовчуванням; `false` вимикає лише Telegram для цього ручного запуску, залишаючи тести, summary та TRX-артефакти.
- `target=All, suite=All` запускає основний проєкт без `--filter`; API не дублюється для кожного браузера. Існуючі Explicit-кейси автоматично не вмикаються. Тести репортера виконуються окремо та також включаються у фактичні підсумки як Unit.
- Suite-фільтри використовують NUnit-категорії; browser та workers передаються runner як `Playwright.BrowserName` та `NUnit.NumberOfTestWorkers`. Finmore залишається NonParallelizable. Погоджені бізнес-очікування не змінені.

Для Premier і WordPress потрібен ручний `allow_operations=true`; погоджені демо DemoQA та Finmore не потребують цього прапорця: входи й операції лише з дозволеними власними тестовими даними. Для Premier на чинному production потрібні **обидва** `environment=PROD` та `allow_production=true`. Це ручний виняток за уточненням користувача; PR/push ніколи не вмикають production. Стандартна PROD-реєстрація залишається Explicit через CAPTCHA.

STAGE не підміняється production. Для нього встановіть repository/environment variable `PREMIER_STAGE_URL` та додайте його реальний непродуктивний host у stage allowlist `Config/environments.json`. Наявний `.env.stage` із production URL не є готовим STAGE. Для API/E2E-only suite Premier URL не потрібен.

У GitHub налаштуйте Environments `CI`, `STAGE`, `PROD`; для STAGE/PROD — дозволену default branch та потрібні approval rules. Ручний workflow має бути у default branch. Поточний тригер push налаштовано на `main`.

Для відповідних ручних наборів використовуються Secrets:

- `TEST_USER_EMAIL`, `TEST_USER_PASSWORD` — дозволений Premier-профіль;
- `WP_USER`, `WP_APP_PASSWORD` — дозволений тестовий WordPress;
- `FINMORE_USER_EMAIL`, `FINMORE_USER_PASSWORD` — дозволений публічний демопрофіль, доступний у кожному чистому контексті Finmore;
- variable `FINMORE_ABSENT_EMAIL` — синтетична адреса, гарантовано відсутня у початковому demo fixture;
- `TELEGRAM_BOT_TOKEN`, `TELEGRAM_CHAT_ID` — доставка після довіреного workflow.

Відсутні обов’язкові дані live-suite зупиняють preflight, не створюють зелений порожній прогін. Назва environment у ручному запуску визначає Premier; WordPress і Finmore зберігають власні тестові цілі. Значення секретів не додавайте в YAML чи команди, що друкуються.

### Ручний запуск із GitHub

Для Finmore/DemoQA додатковий `allow_operations` не потрібен; для Premier/WordPress потрібен. Повна таблиця робочих конфігурацій і перевірені причини відмов: [configuration-check-2026-12-21.md](docs/verification/configuration-check-2026-12-21.md).

Після публікації workflow у default branch: **GitHub → Actions → Автотести → Run workflow → main**. Виберіть target/suite/environment/browser, за потреби workers; прапорець **Send report to Telegram** початково увімкнений. Для live-сценаріїв підтвердьте наявні операційні дозволи, потім натисніть **Run workflow**.

Для першої перевірки без live-запитів виберіть `suite=Unit`, `environment=STAGE`, `browser=chromium`, `workers=1`, `send_telegram=true`; `allow_operations=false` і `allow_production=false`. Цей Unit-набір не потребує Premier STAGE URL або облікових даних сайтів. Застосовуються чинні GitHub Environment approvals; для фактичного повідомлення потрібні наявні Telegram Secrets.

За поточними defaults `suite=All`, `environment=STAGE`: такий live-набір потребує справжнього STAGE, підготовлених даних і явного `allow_operations=true`. Значення `Default` з ілюстрації не додавалося як вигадане середовище. Усі старі defaults залишені без змін.

Повна таблиця параметрів, наявні Secrets/Variables/Environments, результати локальної перевірки та обмеження: [manual-workflow.md](docs/architecture/manual-workflow.md).

### Каталог сайтів і рання діагностика

Єдині suite/required keys/operations/browser та чинні фіксовані URL описані у [Config/sites.json](Config/sites.json). Його читають PowerShell runner і C# fixtures. Premier URL додатково проходить наявну environment/host policy; `environment=STAGE` не перемикає WordPress, DemoQA або Finmore на інший сайт. Новий сайт потребує запису в каталозі, справжніх PO/категорій і відповідної опції workflow, а не копії бізнес-тестів під іншим URL.

Manual-only preflight `-ValidateOnly -CheckCredentials` перевіряє ключі вибраної системи до build/browser install. PR/push мають фіксовані безпечні профілі; встановлення браузера використовує результат цього самого run plan. Для збоїв зберігається окремий `diagnostics-…` artifact зі статусами етапів та безпечною класифікацією помилок. HTML показує selected target/suite і систему в кожному рядку. Raw console, screenshots і traces із потенційними credentials не публікуються автоматично.

Результати поточного аудиту, підтверджені обмеження середовищ і пріоритети: [framework-audit-2026-12-21.md](docs/architecture/framework-audit-2026-12-21.md).

### Вибір системи та повторний запуск

`target` перетинається із `suite`. Несумісна комбінація відхиляється до виконання; наприклад WordPress + UI. `suite=Unit` ігнорує target і запускає спільні Unit без сайтів. Репортер перевіряється один раз у кожному прогоні.

| target | Підтримувані suite, крім спільного Unit |
|---|---|
| All | All, Smoke, Regression, UI, API, E2E |
| Premier | All, Smoke, Regression, UI |
| WordPress | All, Regression, API |
| DemoQA | All, Regression, UI |
| Finmore | All, Smoke, Regression, UI, E2E |

Локальний запуск використовує той самий контракт:

```powershell
# Лише план: без build, виконання тестів і звернень до сайтів
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Target Finmore -Suite E2E -PlanOnly
# Локальні Unit + reporter, окремий каталог результатів при кожному повторі
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Suite Unit
# Лише погоджений тестовий WordPress; потрібні WP_USER / WP_APP_PASSWORD
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Target WordPress -Suite All -AllowOperations
```

Після початкового restore скрипт локально збирає обидва проєкти; `-NoBuild` використовує готові збірки. Process env має пріоритет над `.env`; Premier також використовує `.env.stage`/`.env.prod`. Перевіряються лише ключі вибраних систем. Сирі результати залишаються локально в `results/local/<унікальний-run>/raw`, очищені TRX і summary — у сусідньому `report`. Локальний скрипт не надсилає Telegram. Повтор через **Run workflow** або **Re-run jobs** має окремі paths за run ID/attempt.

CRUD WordPress готує власний запис для кожного залежного сценарію, реєструє створені ID до assertions і очищає лише ці ID у TearDown. Помилка основного тесту зберігається при вторинній помилці очищення. UI використовує наявні окремі контексти; бізнес-очікування та Explicit не змінені.

Результати локальної інтеграції та межі live-перевірки: [full-suite-integration-plan.md](docs/architecture/full-suite-integration-plan.md).

### HTML-звіт та діагностика CI

Сирий стандартний TRX є джерелом фактичних outcomes, тривалостей та лічильників. Команда наявного репортера `workflow-report RAW_PATH OUTPUT_PATH` формує summary та автономний **index.html** із результатів очищених стандартних TRX. З публікаційних копій вилучені Output/ErrorInfo, screenshots/attachments, значення аргументів, machine/user paths; ID, outcomes, timings та counters зберігаються. Службові назви варіантів нормалізовано. Це не приховує падіння тестів.

Артефакт `html-report-<run>-<attempt>-<job>-<target>-<browser>` містить `index.html`. Завантажте ZIP у розділі Artifacts запуску, розпакуйте й відкрийте `index.html` у браузері. Усі стилі та скрипти вбудовані; сервер не потрібен. Окремий `summary-...` містить Markdown і `telegram-summary.json`. Зберігання — 14 днів у межах repository policy. Завантаження потребує відповідних прав GitHub; посилання перестає діяти після видалення/expiry. Після failure виконується `always()` upload; cancellation/втрата runner можуть не дати його завершити.

Raw console та failure snapshots залишаються у тимчасовому каталозі runner і не друкуються/не завантажуються: вони можуть містити введені значення. У цьому етапі нові traces чи screenshots не ввімкнено. Початковий exit code тестів зберігається; жодні репорти чи сповіщення не перетворюють failed job на success. Немає TRX або виконано 0 тестів — це помилка звіту, не успіх.

### Telegram у новому CI-профілі

Workflow задає `REPORT_PROFILE=trx`: точний шаблон Framework Architect v1.1 із SUCCESS/WARNING/FAILED/CANCELLED, п’ятьма лічильниками, 10 сегментами, датою Europe/Kyiv та фактичними UI/API/E2E/Unit. Тестові помилки, build/runner/report/upload failure і cancellation не приховуються. Якщо adapter позначає NUnit Ignore/Explicit як NotExecuted, це явно пояснюється без вигаданого розподілу.

Дві URL-кнопки в окремих рядках: **📥 Download Report** → реальний HTML artifact-url, **🔗 GitHub Actions** → run URL. Без артефакту — **Report unavailable**, без фальшивого download URL. Одне повідомлення після довіреного push/manual; для manual — лише якщо `send_telegram=true`. Автоматичні запуски зберігають попередню політику незалежно від цього ручного прапорця. PR і Dependabot не отримують секретів сповіщень. Відсутні Telegram secrets або помилка доставки позначають окрему помилку job.

Локальний перегляд без надсилання:

```sh
REPORT_PROFILE=trx TELEGRAM_SUMMARY_PATH=path/to/telegram-summary.json \
  dotnet run --project tools/TestReporting/TestReporting.csproj -- telegram --dry-run
```

Без реальних GitHub run/artifact metadata preview не вигадує посилання. Живий workflow чи sendMessage агент автоматично не запускає.

### Наявний HTML/Pages — необов’язкова локальна можливість

Попередні `generate`, `publish` та legacy Telegram formatter збережено для сумісності; локальна генерація HTML з попереднього розділу працює як раніше. Workflow генерує автономний HTML для завантаження та не виконує Pages publication; `PUBLISH_TEST_REPORTS` більше не вмикає автоматичну публікацію в ньому. Новий HTML-сервер не додавався. Виклик `publish` потребує окремого дозволу й налаштування TEST_REPORTS_REPOSITORY/TEST_REPORTS_PAGES_TOKEN, як і раніше.

Докази локальної перевірки та відомі обмеження: [workflow-update.md](docs/architecture/workflow-update.md).
