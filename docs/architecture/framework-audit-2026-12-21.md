# Аудит та оптимізація framework — 2026-12-21

## Робочий стан: AUDIT

Baseline: main 9657d37; .NET 10 / NUnit / Playwright / VSTest, два test projects, існуючий HTML/TRX reporter, Telegram. Попередня локальна перевірка: 54 + 74 Unit Passed. Сторонні .DS_Store, .agents/, AGENTS.md не змінюються.

Перевірений CI push run 50754350171 для повного SHA 9657d37d683323e5b068eb75cac81441a74610c8: tests і telegram success, включно з HTML upload. Це safe smoke + Unit, не повний live manual. Перший запит API з коротким SHA повернув порожній список; підтвердження отримано з повним SHA. Новий CI запуск не ініційовано.

## Пріоритети та план точкових змін

| Пріоритет | Підтверджена проблема / дія |
|---|---|
| P0 | isSensitive маскує текст значення в Clicker, але exception/call log з Fill/ToHaveValue може містити значення; санітизувати ці відмови, позначити account email як sensitive |
| P1 | Перевірка credentials виконується після restore/build/browser install; додати ранній manual-only preflight без передачі secrets PR-коду |
| P1 | Target/suite/URLs дублюються між PS та C#; один невеликий JSON-каталог чинних систем, без вигаданого спільного бізнес-контракту |
| P1 | У HTML/summary немає однозначного selected target; додати metadata без зміни формату Telegram |
| P1 | Raw diagnostics не завантажуються через секрети; зберігати безпечний діагностичний log зі статусами і класифікацією помилок, відокремити чутливі browser artifacts |
| P2 | ClickAndWaitForUrlAsync створює зайвий незавершений wait; очікувати вже створений task замість другого очікування |
| P2 | Performance GET за чужим фіксованим ID=1 не перевіряє успішність; готувати власний draft і перевіряти відповідь, поріг часу зберегти |
| P2 | PR/push policy можна змінити явним CLI Suite; примусово застосовувати чинний автоматичний профіль |
| P3 | Matrix/cache: без незалежних live-прогонів і вимірювань не додавати; чинні API/Finmore serial правила зберегти |

## Межі

Не змінюються бізнес-очікування, public contracts, runner, packages, цільові hosts, відомі Explicit та заблоковані AUTH-кейси. Спільні PO зберігаються там, де реальний UI спільний; Premier і Finmore не вважаються однаковими системами лише через наявність login. Масштабний adapter framework не потрібен.

Screenshots/traces можуть містити credentials, cookies, network bodies та профілі. Їх автоматична публікація без санітизації суперечить вимозі не розкривати секрети. До перевіреного механізму очищення такі файли не завантажуються; доступні безпечні текстові diagnostics. Цей залишковий обсяг буде явно вказано у фінальному статусі.

Pending: CI FIX → ARCHITECTURE → TEST OPTIMIZATION → VALIDATION. Commit/push/merge і живі CI runs не виконувати.


## CI FIX — виконано локально

Manual-only CheckCredentials preflight додано перед SDK/build/browser; PR-коду не передаються site secrets. Browser install використовує needs_browser із того самого run plan. Автоматичні CLI overrides Suite більше не змінюють PR/push-профіль. Telegram checkout прив’язаний до SHA запуску. Always-кроки зберігають лише дозволені metadata outcomes у diagnostics artifact навіть при ранній відмові.

Перевірено actionlint; синтетичний manual DemoQA preflight без credentials/flags проходить, WordPress без credentials відхиляється до setup. Нових CI runs немає.

Pending: ARCHITECTURE → TEST OPTIMIZATION → VALIDATION.


## ARCHITECTURE — реалізовано, очікує загальної перевірки

Config/sites.json став єдиним каталогом підтримуваних suite/required keys/operations/browser і чинних фіксованих URL. PS run plan та C# fixed-target fixtures читають цей каталог; Premier зберігає окрему політику TEST_ENV/allowlist/production opt-in. Нових targets/адаптерів/пакетів немає. PO залишені специфічними до реального продукту. HTML отримав selected target/suite metadata і назву системи в рядках; diagnostics.log містить лише класифікацію помилок, без сирих payloads.

Pending: TEST OPTIMIZATION → VALIDATION.


## TEST OPTIMIZATION — реалізовано, очікує перевірки

FillAsync більше не виконує visibility assertion + DblClick + editable assertion перед native Fill (мінус три попередні UI-операції на кожне заповнення). Native Playwright actionability/auto-wait залишається. URL wait очікує раніше створений task. Sensitive Fill/value failures санітизуються без inner exception/raw call log; account email позначено sensitive. Performance single GET готує власний published post і перевіряє OK у тому самому anonymous контексті; поріг 1500 ms збережено. Зайві fixture Order видалені; власні IDs і cleanup залишені.

Локальні regression checks охоплюють sensitive call log, відсутність додаткових pre-fill UI-операцій, site catalog/fallback, точний DemoQA manual preflight та захист автоматичних профілів.

Pending: VALIDATION.


## Додаткові підтверджені findings під час live validation

- DemoQA all-fields: value Subjects стає порожнім, aria-expanded=false; вузький DOM probe підтвердив activeElement.id=dateOfBirthInput. Datepicker асинхронно повертає фокус після вибору дня й скидає subject query. Тимчасова заміна на клавіатурне введення не допомогла; її відхилено, Fill збережено. Виправлення: перед продовженням чекати Calendar hidden та DateOfBirth focused. Цільовий повтор Passed. Probe видалено з коду, штучні timeout/retry не додавалися.
- Три WP-сценарії на погодженому dev-стенді завершилися TimeoutException на підготовчому POST (30000 ms). Серверну несправність не доведено; результат запитів на сервері невідомий, ID не отримано, гарантоване очищення цих потенційних записів не підтверджено. Повторних POST після таймаутів не виконано.
- У старих raw API exceptions містився Authorization header. SendAsync у PostsApiComponent тепер прибирає raw message/inner exception для Playwright/timeout failures усіх HTTP-методів, зберігаючи факт/технічний тип помилки. Registry продовжує cleanup після санітизованих transport errors. Додано синтетичні regression tests. Значення не перенесені в документи/код/публічні звіти. Відповідні WP credentials потребують ротації через вже наявні raw логи; агент credentials не змінював.
- Guest AUTH-019 Finmore Passed із новим SiteCatalog; входи/зміна даних не виконувалися. Premier STAGE не має працездатного конфігурованого non-production host (stage allowlist містить лише production hosts, які validator відхиляє); новий URL не вигадувався, production у цій задачі не запускався.

Поточний стан: виправлення виконані; завершальна Unit/DemoQA/report validation та review pending.


## VALIDATION — фінальний стан

| Перевірка | Фактичний результат |
|---|---|
| Restore обох проєктів | Exit 0, up-to-date; macOS CSSM_ModuleLoad diagnostic не зупинив restore |
| Build обох проєктів | Exit 0, 0 warnings/errors |
| Основні Unit | 71 Passed, 0 Failed, 0 Skipped |
| Reporter Unit | 75 Passed, 0 Failed, 0 Skipped |
| Локальний runner, All + Unit | 146 Passed, Incomplete=False, первинний exit 0 |
| Повний DemoQA All після focus-fix | 15 Passed, 0 Failed, 1 NotExecuted (наявний Explicit Close); reporter 75 Passed; разом 90 Passed із 91 |
| Finmore guest AUTH-019 | 1 Passed; без входу/submit |
| WordPress: ReadById, Update, single GET performance | 3 Failed на підготовчому POST через 30s timeout; бізнес-перевірки та реальне очищення не підтверджено |
| Premier | Live не запускався: немає налаштованого non-production STAGE; production у цій задачі не тестувався |
| Target/suite discovery | 26 підтримуваних комбінацій непорожні; перевірено під час етапу з 66 Unit. Остаточний All-discovery після доданих перевірок — 152 приклади: 71 Unit + 81 бізнес-приклад (включно з 2 існуючими Explicit) |
| Invalid target/suite, early credentials, PR/push profiles | Passed у RunPlanTests; нових live дозволів не вмикають |
| Actionlint 1.7.7 / diff --check | Exit 0 |
| GitHub live validation цієї робочої ревізії | Не запускався; доступний baseline push 50754350171 мав 129 Passed, HTML upload та Telegram success |

Артефакти поточної перевірки (локальні, gitignored):

- `results/local/20261221-103431-466b59e6-All-chromium/` — Unit raw TRX, очищені TRX, HTML, summary, diagnostics.log.
- `results/local/20261221-103428-38454070-DemoQA-chromium/` — кінцевий DemoQA raw TRX, HTML і diagnostics. NotExecuted не приховано.
- `results/audit-20261221/finmore/finmore-guest.trx` — guest smoke.
- `results/audit-20261221/wordpress/wordpress.trx` — початкові timeout failures; raw містить чутливу діагностику, не публікувати.
- `results/audit-20261221/demoqa-focus-fix/focus-fix.trx` — цільовий Passed після виправлення гонки; початкові failed і DOM probes збережено локально як докази, не оголошені Passed.
- `results/audit-20261221/discovery.txt` — остаточні 152 знайдені приклади.

Порівняння: основні Unit 54 → 71 (+17 цільових regression checks), reporter 74 → 75; кількість бізнес-прикладів незмінна. Перед Fill усунуто 3 зайві попередні UI-операції. Вимірювань загального прискорення/стабільності на серії прогонів немає, відсотки поліпшення не заявляються. Нових пакетів, timeouts, retries, skip або послаблень assertions не додано. Existing Explicit залишені.

## Змінені компоненти

| Файли | Призначення |
|---|---|
| `.github/workflows/tests.yml`, `tools/ci/Invoke-Tests.ps1`, `tools/ci/Test-RunPlan.psm1` | Ранній selected credentials preflight, єдиний run plan, browser output, fixed automatic profiles, SHA checkout, safe diagnostics artifact |
| `Config/sites.json`, `Config/SiteCatalog.cs`, `Config/FinmoreTestConfig.cs`, `TestProject.csproj` | Спільний каталог; копія у test output; чинні fixed URLs без fallback |
| `Pages/PracticeFormPage.cs`, `Tests/ApiTestBase.cs` | Споживання SiteCatalog; очікування datepicker focus |
| `Action/Clicker.cs`, `Tests/SignInTests.cs` | Native fill/clear, focus для typing, sensitive failures/email, одноразове URL-очікування |
| `Components/PostsApiComponent.cs`, `TestData/OwnedPostRegistry.cs` | Санітизація transport exceptions, продовження cleanup після санітизованої помилки |
| `Tests/PerformanceTests.cs`, `Tests/ValidationTests.cs` | Власний single-GET fixture, успішність відповіді, видалення непотрібного Order |
| `Tests/RunPlanTests.cs`, `Tests/ClickerTests.cs`, `Tests/SiteCatalogTests.cs`, `Tests/PostsApiComponentTests.cs`, `Tests/OwnedPostRegistryTests.cs` | Цільові Unit regression checks |
| `tools/TestReporting/WorkflowReport.cs`, `tools/TestReporting/WebReport.cs`, `tools/TestReporting.Tests/WorkflowReportingTests.cs` | Site/suite metadata, site per row, safe diagnostics, Unit classification |
| `README.md`, цей документ, `framework-audit-review-2026-12-21.md` | Актуальна конфігурація, findings, рішення, перевірки та межі |

## Completed / pending

AUDIT → CI FIX → ARCHITECTURE → TEST OPTIMIZATION завершено точковими змінами; локальна VALIDATION завершена в доступному обсязі. Не виконано commit/push/merge та запуск нового GitHub workflow. Сторонні зміни користувача збережено.

Pending: ротація WP credentials після raw-log exposure; перевірка доступності/результату timed-out POST з отриманням лише власних ID без масового видалення; повтор API після відновлення; справжній Premier STAGE; дозволений manual CI після публікації; узгоджена безпечна санітизація screenshots/traces до їх CI upload. Matrix/cache не додані без даних про виграш або потребу в додатковому паралелізмі.
