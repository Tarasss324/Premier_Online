# Оновлення Workflow за Framework Architect v1.1

Дата: 2026-12-20. Статус: **реалізовано й перевірено локально; GitHub-запуск не виконувався**.

## Підстава та зміни

Користувач доручив «зміни Workflow» після перевірки відповідності новому скілу. Раніше погоджено поступове вдосконалення, TRX як основний артефакт та безпечну політику PR/main. Також користувач уточнив, що Premier має використовувати своє чинне оточення; його стандартний ручний прогін prod уже підтвердив 14 Passed. Тому PROD збережено як **окремий ручний виняток** з двома явними прапорцями, без автоматичного production на PR/push. Це не послаблює TestEnvironment та не перейменовує production на STAGE.

- `.github/workflows/tests.yml`: workflow_dispatch із environment/browser/suite/workers; All без suite-фільтра; окремі allow_operations/allow_production; PR без secrets, push main — safe Smoke; стандартний TRX artifact та summary через always; одна окрема Telegram job; без Pages publication.
- `tools/ci/Invoke-Tests.ps1`: allowlist усіх inputs, перевірка default branch та реального STAGE host, явний opt-in PROD, окремі fixture credentials. Browser/workers реально передаються NUnit/Playwright. Native test exit code повертається без підміни; raw stdout не друкується й не публікується.
- `tools/TestReporting/WorkflowReport.cs`: повторно використовує наявний TRX parser та RunNotification; команда workflow-report. Підсумок включає всі фактичні suite/reporting результати один раз. Новий профіль не генерує HTML і не звертається по baseline до GitHub.
- `tools/TestReporting/WorkflowTelegramFormat.cs`: новий CI-профіль REPORT_PROFILE=trx — точний шаблон скіла. Legacy/local formatter, HTML generator і publisher збережені; у workflow не викликаються.
- `tools/TestReporting/Program.cs`, `RunNotification.cs`, `TelegramMessage.cs`, `TestDiagnostics.cs`: мінімальне підключення нового профілю, фактичні типи тестів і підтримка стабільних AUTH-ID у повідомленні про failure.
- NUnit metadata: додано API/Regression/Smoke до відповідних існуючих класів/методів; single-case назви Finmore містять погоджений AUTH-ID через TestCase(TestName=...). Assertions, пріоритети, передумови, рівні й наявні Explicit не змінювалися. API/E2E filter знаходить 21 реальний приклад: 20 API + 1 E2E.

## Тригери та фактичний обсяг

| Подія | Виконання | Секрети / зовнішні дії |
|---|---|---|
| PR, включно з fork | Build, configuration Unit, reporter tests | Немає live-сайтів, credentials чи Telegram |
| Push main | Те саме + Finmore AUTH-019 (guest) | Немає submit/login/write; немає production |
| Manual, default branch | All/Smoke/Regression/UI/API/E2E/Unit; Chromium/Firefox/WebKit; workers 1/2/4 | Live-набори вимагають allow_operations; Premier PROD також allow_production; scoped credentials передаються лише manual-кроку |

Manual Unit не потребує auth/write дозволу. All запускає основний проєкт без --filter, а не лише Finmore; стандартна семантика NUnit Explicit збережена. API виконується один раз у вибраному запуску, browser matrix не додавали. Infrastructure/reporting Unit також включені у фактичний total і позначені як Unit, щоб лічильники не були вигадані.

## Приватність TRX і статуси

Сирі TRX залишаються локальним джерелом результатів. Для upload створюється відредагована **стандартна TRX-копія**: незмінні outcomes, ID, timings і counters; збережені службові adapter/assembly metadata та зв’язки test entries/lists. Вилучено Output/ErrorInfo, snapshots, attachments, TestSettings, user/machine paths, секретні значення й аргументи назв. Публічні назви варіантів нормалізуються; первинні падіння залишаються Failed/Broken за фактичним outcome.

Новий Telegram-профіль показує SUCCESS/WARNING/FAILED/CANCELLED, п’ять лічильників, 10 сегментів за пропорційним округленням, фактичні UI/API/E2E/Unit, дату Europe/Kyiv та два окремі рядки кнопок: Download Report → **реальний** TRX artifact-url; GitHub Actions → run URL. Без артефакту — Report unavailable, без підставленого URL. Summary download failure та failed test/build/report/upload job не перетворюються на SUCCESS. NotExecuted відображає сирий TRX outcome з поясненням обмежень NUnit adapter.

Raw console та form values не завантажуються, нові screenshots/traces не вмикалися. Retention залишено 14 днів; paths/artifact names включають run/attempt/job/browser. Звітність не публікується відкритою вебсторінкою. Telegram надсилається лише довіреним push/manual на default branch; cancellation обробляється best effort, runner loss може перешкодити upload/notification.

## Локальна верифікація

- `dotnet build TestProject.csproj --no-restore`: **0 errors, 0 warnings**.
- `actionlint 1.7.7 .github/workflows/tests.yml`: **без помилок**. Лінтер тимчасово встановлений у /tmp, project dependencies не змінено.
- PowerShell parser: **syntax OK**.
- 8 ізольованих preflight-перевірок: PROD opt-in, відсутній opt-in, prod під назвою stage, shell-подібний browser input, workers поза allowlist, недовірена branch, відсутній операційний дозвіл, PR без секретів — **усі очікування виконані**.
- 3 перевірки із mocked native runner: All без --filter; API та E2E зі своїми категоріями; Firefox і workers=2 справді передані; ненульовий exit=7 збережено — **успішно**, без живих запитів.
- Реальний новий push-шлях через Invoke-Tests.ps1: **24 Passed / 0 Failed / 0 Skipped** (23 configuration Unit + AUTH-019), без production/входу.
- Увесь reporting test project: **72 Passed / 0 Failed / 0 Skipped**, включно з попередніми 52 legacy-тестами. Нові перевірки охоплюють redaction, збереження outcomes, missing/invalid TRX, XML external entities, точні статуси, URLs, HTML escaping/довжину, 72/73 = 98.6%, округлення progress, upload/download failure.
- Локальне агрегування реальних двох TRX: **96 results / 96 Passed**, summary та стандартні TRX-копії сформовано без HTML. Це агрегація зазначених локальних запусків, **не GitHub Actions run**.
- Telegram --dry-run виконано без відправлення. За відсутності справжніх GitHub artifact/run metadata preview показує Report unavailable, не вигадує дійсні посилання.

Локальні артефакти (ігноруються Git): [suite TRX](../../results/workflow-update/smoke/suite/suite.trx), [reporter TRX](../../results/workflow-update/reporter/workflow-reporting.trx), [safe copies та summary](../../results/workflow-update/public/).

Офіційні контракти, використані під час реалізації: [Playwright .NET runner options](https://playwright.dev/dotnet/docs/test-runners), [upload-artifact](https://github.com/actions/upload-artifact), [setup-dotnet](https://github.com/actions/setup-dotnet). Існуючі major refs actions збережено, без невмотивованої міграції runner чи пакетів.

## Що потрібно в GitHub

1. Merge/push погодженої зміни у default branch, де має бути workflow_dispatch. Агент цього не виконував.
2. Environments CI/STAGE/PROD: CI без privileged secrets; для live environments — дозволена default branch та правила погодження за політикою власника.
3. Для ручних live suites потрібні чинні Secrets TEST_USER_EMAIL/PASSWORD, WP_USER/APP_PASSWORD, FINMORE_USER_EMAIL/PASSWORD за обсягом suite; variable FINMORE_ABSENT_EMAIL. Реальні секрети не входять до змін.
4. Для STAGE потрібен справжній PREMIER_STAGE_URL **і** відповідний непродуктивний host у stage allowlist. Поточний .env.stage з production URL навмисно не приймається. Чинний Premier можна обрати вручну через PROD та явні opt-in.
5. TELEGRAM_BOT_TOKEN/CHAT_ID — для реальної доставки. Наявність/правильність секретів і захистів GitHub не перевірялися.

GitHub workflow, upload/download GitHub artifacts та Telegram sendMessage **наживо не запускалися**. Це залишається перевіркою інтеграції після публікації змін і надання потрібних repository/environment settings.

Відомі Finmore AUTH-005/021 product failures не змінені: ручний All/Regression/UI із налаштованими даними може бути Failed через них. Це коректний результат тестування, а не причина змінити assertions чи ігнорувати exit code. Чотири нереалізовані кейси залишаються за погодженими блокерами.

## Передача на рев’ю

Automation Code Reviewer: перевірити workflow if/permissions/default-branch boundaries, строгість preflight, відсутність secrets у PR та artifacts, збереження raw outcomes/exit codes, відповідність шаблону. Automation Test Implementer: використовувати реальні category/CaseId та існуючі options, не обходити відсутні дані чи product failures. Незалежне рев’ю не заявляється виконаним; remote integration — Not verified.
