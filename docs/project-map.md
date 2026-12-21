---
schema_version: 1
approval_status: Approved
verification_status: VALID
last_verified_commit: dd86d2caad00660c93e9c92bef6f550de460b359
last_verified_at: 2026-12-21
verification_scope: "Local working-tree review 2026-12-21; see docs/architecture/ai-infrastructure-review.md; not a verified HEAD or remote CI"
sources: [AGENTS.md, Config/sites.json, Config/run-profiles.json]
shared_dependencies: [TestProject.csproj, tools/ci/Test-RunPlan.psm1]
---
# Project Map

Остання оглянута база: `dd86d2caad00660c93e9c92bef6f550de460b359` (2026-12-21). Ця карта описує базу й погоджені working-tree доповнення AI infrastructure; не засвідчує їх коміт. Актуальність перевіряти за джерелами/diff, не лише HEAD. Структурні зміни оновлюють карту, локатор/метод — лише за зміни навігації.

## Стек і точки входу

C# net10.0, Nullable, NUnit/VSTest. `TestProject.csproj`: Microsoft.Playwright.NUnit 1.64.1, Microsoft.NET.Test.Sdk 18.12.0, NUnit3TestAdapter 6.3.1, DotNetEnv 3.2.0, Logging 11.0.1; поточні версії дивись у csproj. NUnit постачається транзитивно Playwright.NUnit. Репортер і його NUnit 3.13.2 tests — окремі net10.0 проєкти `tools/TestReporting/`, `tools/TestReporting.Tests/`. SDK на машині baseline 10.0.403, CI setup-dotnet 10.0.x; global.json/solution не було. Не мігрувати runner/BDD.

## Архітектура й власники

| Шлях | Призначення / залежності |
|---|---|
| Tests/UiTestBase.cs | Premier PageTest; Pages/Components, конфігурація URL перед навігацією |
| Tests/Finmore/FinmoreTestBase.cs | Finmore PageTest, ізоляція, auth/data передумови, nonparallel |
| Tests/PracticeFormTests.cs | DemoQA PageTest; власні дані форми |
| Tests/ApiTestBase.cs | WordPress Playwright API lifecycle; owned-post cleanup |
| Tests/*Tests.cs | Бізнес UI/API й Unit для config/run-plan/registry/clicker/API; категорії визначають scope |
| Pages/, Components/ | Page Objects і UI/API компоненти; Finmore в однойменних підкаталогах |
| Action/ | Clicker/ClickActions/Logger; реальна назва однина, не створювати Actions дубль |
| TestData/ | Credentials і моделі даних; OwnedPostRegistry обліковує лише власні записи |
| Config/ | TestConfig, FinmoreTestConfig, SiteCatalog, EnvironmentPolicy; sites/environments/run-profiles.json |
| tools/ci/Test-RunPlan.psm1 | Єдиний resolver target/suite/profile й імпорт local env; approval policy |
| tools/ci/Invoke-Tests.ps1 | Preflight, browser/workers/filter, suite TRX, локальна HTML генерація |
| scripts/quality-gate.sh | Спільна точка gate → tools/ci/Invoke-QualityGate.ps1; Bash + PowerShell 7 + .NET 10 |
| .github/workflows/tests.yml | prepare → tests → telegram; workflow_dispatch/PR/push main |
| tools/TestReporting/ | TRX parser, safe HTML/export, summary, Telegram; шаблон report.html |
| tools/TestReporting.Tests/ | Локальні regression-тести parser/формату/доставки без живої відправки |

Життєвий цикл UI забезпечує NUnit PageTest, не BeforeScenario/AfterScenario. Page Objects створюються у SetUp; lazy DI не впроваджується. Headless default; для headed використовувати Playwright.LaunchOptions.Headless=false у прямому дозволеному NUnit запуску. Автоматичний screenshot/trace teardown у базах не налаштований; не стверджувати наявність.

## Сайти й конфігурація

| Site | Категорії / модулі | Адреса й профілі |
|---|---|---|
| Premier | UI: home/header/sign-in/registration | Production host у Config/sites.json; доступного погодженого non-production профілю немає; запуск заблокований resolver |
| WordPress | API: CRUD/validation/performance | dev.emeli.in.ua; WordPress-All, власні записи/cleanup; потрібні WP_USER/WP_APP_PASSWORD |
| DemoQA | UI: practice form | demoqa.com; DemoQA-All, browser, без site credentials |
| Finmore | UI/E2E: authentication | finmore.netlify.app; Finmore-All/Smoke/UI/E2E, auth/data permissions і відповідні FINMORE_* settings |
| All / Unit | Локальні спільні перевірки | Unit, GitHub Environment CI, без зовнішнього сайту |

Config/sites.json — supported suites/URL/settings. Config/run-profiles.json — доступні готові профілі й GitHub/target environment. Config/environments.json — Premier allowlist/production guard; stage label сам по собі не робить production безпечним. .env/testcredentials.json локальні та gitignored, значення не читати в чат. Finmore має окремий config. Профіль не є новим дозволом для поточної сесії.

## Маршрути задач і пам’ять

AGENTS.md — маршрути й глобальний контракт. `.agents/skills/`: requirements-product-analyzer → automation-test-designer → automation-test-implementer → automation-code-reviewer; погодження між аналізом/дизайном/кодом. automation-framework-architect — спільна інфраструктура/CI/context/reporting. Локальний fix не запускає весь ланцюжок.

`docs/analysis/authentication/product-analysis.md` і `test-cases.md` — Finmore BR/AUTH ID/погоджений дизайн/мапінг; це Functional Memory, не копіювати. `implementation-review.md` — історична передача. `docs/architecture/` — попередні аудити, run profiles/manual workflow, quality-gate.md і reporting-contract.md (повний погоджений шаблон, завантажувати лише для reporting); документи минулих ревізій — історичні докази. `docs/verification/` — фактичні попередні прогони, не гарантія поточного Passing. `docs/decisions.md` — поточні AI-DEC; `docs/tasks/` — checkpoints незавершених задач. `docs/architecture/ai-infrastructure-benchmark.md` — відтворюваний план, не виміряна економія.

## Команди й перевірка

```sh
dotnet restore TestProject.csproj
dotnet restore tools/TestReporting.Tests/TestReporting.Tests.csproj
scripts/quality-gate.sh --mode STANDARD --phase build
scripts/quality-gate.sh --mode STANDARD --allow-tests
scripts/quality-gate.sh --allow-tests --filter 'FullyQualifiedName~ConfigurationTests'
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile Finmore-E2E -PlanOnly
# Лише план, не звертається до сайту
```

Gate default — Unit; без --allow-tests обов’язковий test phase BLOCKED. `--site` зіставляється з погодженим профілем; `--filter` звужує його, не замінює scope. Live WordPress/Finmore вимагає також операційного дозволу; параметри/exit/status — docs/architecture/quality-gate.md. Browser install для дозволених UI: `pwsh bin/Debug/net10.0/playwright.ps1 install chromium` після build. Не виконувати full regression/production без scope.

CI profiles/browser/workers зберігаються; PR Unit без site secrets, push Unit + AUTH-019 guest. Похідні звіти формуються з suite/reporter TRX, Telegram — окремий always-job з чинним форматом для всіх гілок/events; reporter checkout із default branch, без send_telegram input. Raw console/секрети не публікуються; safe HTML/summary/diagnostics/gate JSON — artifacts. Новий gate не надсилає Telegram. Remote CI не підтверджено локальним build.
