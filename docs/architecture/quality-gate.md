---
schema_version: 1
approval_status: Approved
verification_status: VALID
last_verified_commit: dd86d2caad00660c93e9c92bef6f550de460b359
last_verified_at: 2026-12-21
verification_scope: "Local working-tree validation; see ai-infrastructure-review.md; remote CI not verified"
sources: [scripts/quality-gate.sh, tools/ci/Invoke-QualityGate.ps1, tools/ci/Invoke-Tests.ps1, .github/workflows/tests.yml]
shared_dependencies: [Config/run-profiles.json, Config/sites.json, tools/ci/Test-RunPlan.psm1]
---
# Quality Gate

Єдина точка macOS/Linux: `scripts/quality-gate.sh` → PowerShell 7 → наявні resolver/runner і .NET 10. Без нового runner/service. Параметри не виконуються через eval; test filter перетинається з дозволеним профілем у дужках. Legacy Invoke-Tests залишається сумісним; новий gate є рекомендованою локальною й CI точкою.

## Запуск

```sh
# Build, analyzers, базові архітектурні правила; без тестів/сайту
scripts/quality-gate.sh --phase build
# Локальні Unit і reporter, включно з build, без сайту й Telegram
scripts/quality-gate.sh --mode STANDARD --allow-tests
# Цільове звуження Unit; reporter перевіряється окремо, один раз
scripts/quality-gate.sh --allow-tests --filter 'FullyQualifiedName~ConfigurationTests'
# Явно неповна перевірка — NOT RUN для виконання тестів
scripts/quality-gate.sh --skip-tests
# Контрактні тести gate (синтетичний dotnet, без мережі)
python3 scripts/test-quality-gate.py
```

`--help`: mode MINIMAL/STANDARD/EXTENDED/DEEP; phase full/build/test (default full); profile (default Unit); site; filter; browser chromium/firefox/webkit; workers 1/2/4; output; allow-tests; allow-operations; skip-tests. Режим обирає обсяг ручної оцінки й контексту, не довільний Full Regression; автоматизований мінімум однаковий. Розширення Targeted → Affected → Module → Full задає оператор згідно з ризиком/погодженим scope.

`--site DemoQA` вибирає DemoQA-All; Finmore/WordPress аналогічно; `--site All` без profile означає спільний Unit, не всі живі сайти. Site з profile має збігатися; All з Finmore-profile не допускається. Premier заблокований resolver, production-профілі не додаються. `--filter` звужує scope, не змінює дозволений site/suite. Workers/browser реально передаються NUnit/Playwright.

Для зовнішнього тесту потрібен дозвіл конкретного запуску, потім `--allow-tests`; WordPress/Finmore також `--allow-operations`. Прапорці є технічним контролем, не замінюють погодження дій/даних/наслідків у діалозі. DemoQA виконує заповнення демоформи, тому теж запускається лише в погодженому scope. Auth budget й synthetic accounts визначаються перед Finmore. Gate не встановлює браузери/секрети й не надсилає Telegram. Прямий legacy runner не набуває нових гарантій gate.

## Перевірки й результати

| Gate | Реалізація / обмеження |
|---|---|
| Q1 Compilation | Restore + build --no-incremental TestProject і TestReporting.Tests (включає TestReporting). Restore failure BLOCKED; compile failure FAILED із первинним exit. |
| Q2 Static Analysis | Усі три проєкти: SDK analyzers, Nullable, AnalysisLevel latest; два test projects: NUnit.Analyzers 4.7.0 PrivateAssets=all (зафіксований доступний пакет із підтримкою NUnit 3+). Попередження не приховуються: --no-incremental повторно запускає компілятор/аналізатори, тому incremental cache не приховує наявні diagnostics. dotnet format --verify-no-changes --severity warn тільки для changed/untracked C# потрібного project; без масового форматування. |
| Q3 Architecture | net10.0, без BDD/SpecFlow/Reqnroll, без NUnit test entry points у Pages/Components/Action/TestData. Простий text scan, не повна перевірка архітектури/секретів; PageTest дозволений. |
| Q4 Test Execution | Спільний runner і reporter tests один раз. Кожна група має окремий TRX; nonzero executed, без DTD/entities, відомі outcomes, завершений run і узгоджені counters. Empty/all skipped/missing/invalid TRX не дає success, навіть якщо інша група Passed. |
| Q5 Functional Coverage | Manual/AI: погоджений scope → код/ID → докази або блокер. Не затверджується автоматично. |
| Q6 Stability | Manual/AI: ризик і первинні результати; цільовий повтор лише за підставою. Не виконується автоматична retry/full regression. |
| Q7 Code Review | Окремий diff-based review, явно self-review або незалежний. Не затверджується скриптом. |

NUnit analyzer [опис пакета](https://www.nuget.org/packages/NUnit.Analyzers/4.7.0) і локальний nuspec визначають підтримку NUnit 3+. Оновлення runtime NUnit/Playwright не виконувалось. Наявні NUnit1033 warnings — використання TestContext.Write* у PerformanceTests, не нові бізнес-дефекти; усунення не входить у цей diff.

JSON має `automated_status`, загальний `status`, Q1–Q7/required/detail, test counters/command_exit, mode/phase, HEAD і working-tree fingerprints. Загальний PASSED не видається автоматично: Q5/Q6/Q7 лишаються NOT RUN до окремих доказів. Успішний автоматизований scope → загальний PASSED WITH WARNINGS. Build/test phases явно часткові; phase test не перевіряє свіжість binaries, CI зобов’язаний виконати build спочатку. Не використовуй test-only як доказ повного gate.

Статуси: PASSED; PASSED WITH WARNINGS; FAILED; BLOCKED; NOT RUN; NOT APPLICABLE. `--skip-tests` дає NOT RUN, не passing; exit 0 означає успішне виконання запитаного часткового scope. Без --allow-tests full/test блокується до build/тестів. Exit 2 — blocked; 64 — usage; failure зберігає початковий native exit code (тому числовий код сам по собі не замінює JSON status). Suite failure має пріоритет над reporter/reporting failure. Gate/runner не роблять retry. Cancellation/process kill не гарантує final JSON.

## Артефакти й CI

Кожен виклик створює унікальний підкаталог `results/quality-gate/<time-guid>/` або всередині `--output`: `quality-gate.json`, `summary.txt`, повні локальні build/runner logs, `raw/suite/suite.trx`, `raw/reporter/reporter.trx`, локальний `report/` зі звичайними HTML/summary/safe TRX. Нова директорія виключає reuse старих TRX. За відсутності pwsh чи некоректного shell argument виклик може завершитися до JSON; stderr/exit є діагностикою bootstrap. XML parser не завантажує зовнішні сутності. Raw console/секрети не публікувати.

У workflow build → browser install → test використовують той самий gate. Tests phase пише suite/reporter outcomes у GITHUB_OUTPUT і використовує наявний RAW_RESULTS, тож існуючі HTML/summary/Telegram steps зберігаються. Передача профілів через env, не interpolation у shell. Manual workflow означає вже наявний вибір дозволеного профілю й чинний preflight; нових permission inputs немає. PR — Unit без site secrets, push — Unit + guest AUTH-019. Gate summaries завантажуються через always, без raw logs. HTML/Telegram дизайн/кнопки/лічильники не змінено. Remote execution перевіряється окремо.

Ручний запуск усіх профілів із Config/run-profiles.json дозволено також із feature-гілок (AI-DEC-007). Unit виконується без site secrets; site-профілі проходять credentials/connectivity preflight, отримують потрібні environment secrets і зберігають перевірки дозволених операцій/URL. GitHub Environment approvals/branch rules не змінюються. tests.safe виконує manual Unit, tests.live — вибраний site-профіль. AI-DEC-008 прибирає branch/event/actor/input фільтри Telegram; job і notify step використовують always(). Репортер береться з default branch, а не з PR/source-branch коду; secrets доступні лише notify step.

Попередній Unit-only виняток AI-DEC-006 замінено AI-DEC-007; минулий блок feature site profiles більше не є очікуваною поведінкою. Віддалений workflow й живі site-тести в межах цієї зміни не запускалися.

Локальна перевірка AI-DEC-007: усі 7 профілів пройшли PlanOnly із feature-гілки; відсутні credentials блокують відповідні site-профілі до мережевих операцій. 20 offline contract tests і 56 RunPlanTests Passed; actionlint, PowerShell syntax і diff-check Passed. Self-review: зміни обмежено branch policy, preflight/live умовами й документацією; Telegram guard і формат звітів незмінні.

Telegram: після кожного workflow job намагається надіслати фактичний summary або повідомлення про неповні/недоступні результати. send_telegram видалено. Відсутні secrets, SDK/репортер, runner або мережа можуть унеможливити доставку; це failure із явною діагностикою. GitHub не надає secrets для недовірених fork/Dependabot PR — без окремого privileged workflow_run доставка таких запусків не гарантується. Живі повідомлення під час локальної перевірки не надсилати.

Перевірка AI-DEC-008: 81 reporter test і 56 RunPlanTests Passed; actionlint/diff-check Passed. YAML перевірено на unconditional job/notify та trusted default-branch checkout; C#/HTML шаблони не змінено. Self-review локального diff; живого Telegram/workflow не запускали. Репортер існує в локальному origin/main.
