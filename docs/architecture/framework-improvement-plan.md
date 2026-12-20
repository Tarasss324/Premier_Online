# Аудит і план удосконалення тестового фреймворку

Статус: **Очікує погодження**. Дата: 2026-12-20. Редакція: 0.3.

Скіл: automation-framework-architect v1.1. На цьому етапі створено лише цей документ; код, CI, налаштування середовищ і погоджені бізнес-очікування не змінювалися.

## 1. Висновок і межі аудиту

Погоджено підхід: поступово вдосконалювати наявний фреймворк (ARC-DEC-001). Є один основний тестовий проєкт net10.0 на Playwright/NUnit, готові Page/Component-рівні, конфігураційні перевірки та окремий інструмент звітності з власними тестами. Створення нового репозиторію, окремого framework-пакета, міграція runner або масове переміщення файлів зараз не виправдані.

Перевірено релевантні проєкти, конфігурацію, fixtures, приклади UI/API-тестів, тестові дані, workflow й код репортера. Релевантного AGENTS.md у попередньо перевіреному робочому дереві не виявлено. Секретні .env, credentials, cookies, browser state та великі артефакти не читалися. Нові build/test/workflow/Telegram-запуски під час цього аудиту не виконувалися. Стан GitHub Secrets/Environments, branch protection, віддалені результати й фактична доступність стендів із Linux runner не перевірені: наявність YAML/README не доводить роботу розгортання чи доставки.

Існуючі результати попереднього етапу Finmore: збірка успішна, 6 тестів без submit/входу Passed; це історична перевірка тієї реалізації, не доказ працездатності всього репозиторію або CI.

## 2. Джерела й поточні компоненти

| ID | Компонент / джерело | Фактичний стан | Потрібне вдосконалення |
|---|---|---|---|
| ARC-SRC-001 | `TestProject.csproj` | net10.0, nullable/implicit usings, Playwright.NUnit 1.64.1, Microsoft.NET.Test.Sdk 18.12.0, NUnit adapter 6.3.1; пакети мають конкретні прямі версії | Немає global.json; NUnit основного проєкту надходить через залежності, інструментальні тести мають окрему пряму залежність NUnit 3.13.2. Підтвердити сумісний наявний graph перед будь-яким оновленням |
| ARC-SRC-002 | `Config/TestConfig.cs`, `TestEnvironment.cs`, `EnvironmentPolicy.cs`, `environments.json` | Типізований environment/URI, process env переважає файли, allowlist, захист від prod під назвою stage/local | Реальний stage не налаштовано: stage містить production-хости, які policy закономірно відхиляє. Немає єдиної конфігурації всіх систем, browser/timeouts/workers як продуктового контракту запуску |
| ARC-SRC-003 | `Tests/UiTestBase.cs` | Наявний PageTest із контекстом на тест; ініціалізація Premier Pages/Components, locale/viewport | База прив’язана до Premier, не повинна ставати базою всіх продуктів. Винести лише спільні опції/діагностику, залишити app-specific підготовку |
| ARC-SRC-004 | `Tests/PracticeFormTests.cs`, `Tests/Finmore/*` | DemoQA та Finmore використовують окремі PageTest; Finmore має категорії, CaseId/Priority, NonParallelizable та opt-in операцій | Узгодити політику цілей/середовищ; не повертати credentials Finmore до Premier config. Власні дані Finmore й 4 відкладені ID залишаються блокерами |
| ARC-SRC-005 | `Pages/*`, `Components/*`, `Action/*` | Page/Component-рівні вже є, Locator/web-first assertions, Clicker та невеликий ClickActions | Clicker змішує ввід, очікування й логування; це не повноцінний рівень бізнес-операцій. Потрібні лише реально повторювані business actions/assertions |
| ARC-SRC-006 | `Action/Clicker.cs` | Базове маскування isSensitive, але винятки логуються повністю; перед fill виконується DblClick; URL-wait створюється та ще раз викликається без використання першого task | Усунути підтверджені зайві UI-дії/некоректне очікування та витоки через exception/Playwright call log; не переписувати всі тести в абстрактний DSL |
| ARC-SRC-007 | `Tests/ApiTestBase.cs`, `Components/PostsApiComponent.cs` | Playwright APIRequestContext, authenticated/anonymous клієнти, dispose в teardown; клієнт CRUD уже є | Контексти спільні для fixture; тіла object/JsonElement замість DTO. Клієнт логічно API-шар, попри назву Components; перенесення не є першою необхідністю |
| ARC-SRC-008 | `Tests/CrudTests.cs`, `PerformanceTests.cs`, `ValidationTests.cs`, `TestData/PostData.cs` | CRUD використовує Order і спільний _createdPostId; PostData переважно object зі статичними назвами; частково є try/finally очищення | Незалежні дані на тест, унікальний run/test marker, гарантоване очищення власних сутностей навіть після assertion failure; dispose API responses; не міняти погоджені status/очікування без уточнення |
| ARC-SRC-009 | `TestData/RegistrationData.cs`, `PracticeFormData.cs`, `TestCredentials.cs` | Є генератор унікальних email, моделі форми й protected credentials loading | Немає спільної політики володіння даними/очищення; builders додавати тільки для сценаріїв, які реально потребують варіацій |
| ARC-SRC-010 | `Tests/ConfigurationTests.cs` | Є локальні unit-перевірки environment-policy | Додати контрактні перевірки suite/filter/operation-policy, коли ці механізми з’являться |
| ARC-SRC-011 | `tools/TestReporting/*`, `tools/TestReporting.Tests/*` | Окремий net10.0 console tool та тестовий проєкт, TRX-парсер, Markdown/HTML, baseline, Telegram, Pages publisher | Не створювати другий репортер. Групи жорстко premier/demoqa/api/unit; Finmore/E2E не відображаються як окремі підтримувані групи |
| ARC-SRC-012 | `.github/workflows/tests.yml` | push/PR/manual, Ubuntu, setup-dotnet, restore/build/browser install, послідовні групи, artifacts, optional publish, Telegram | Немає inputs environment/browser/suite/workers, немає Finmore, автоматичні запуски налаштовані на prod; деталі нижче |
| ARC-SRC-013 | `.gitignore`, `README.md` | Ігноруються bin/obj, .env, credentials, results/TestResults/test-report; є інструкції запуску та доставки | Явно додати погоджені каталоги browser state/auth traces/diagnostics, якщо вони з’являться; документацію узгодити з безпечним запуском |
| ARC-SRC-014 | `docs/analysis/authentication/*` | Погоджені правила й 23 кейси; 19 ID реалізовано | Зберегти ID/очікування. Архітектурний етап не розблоковує відсутні Finmore fixtures або технічні hooks автоматично |

## 3. Ризики й пріоритети

| ID | Пріоритет | Знахідка та наслідок | Дія в плані |
|---|---|---|---|
| ARC-GAP-001 | P0 | Workflow спрацьовує на push/PR та задає TEST_ENV=prod, production URL, ALLOW_PRODUCTION_TESTS=true. Є фільтр fork PR, але для інших подій production opt-in уже ввімкнений самим workflow | Прибрати production із запропонованого CI-шляху; лише погоджені demo/test/stage, до надання stage — build/unit й дозволений read-only smoke |
| ARC-GAP-002 | P0 | WordPress-клієнт видаляє через force=true, CRUD створює publish-записи; workflow запускає їх автоматично за наявності secrets | Окрема явна policy для змінювальних тестів і тестового стенда; не запускати до погодження цілей, даних і наслідків. force-delete не змінювати мовчки на іншу бізнес-поведінку |
| ARC-GAP-003 | P0 | Маскування звичайного повідомлення Clicker не маскує повний exception та ToHaveValue call log; частина API-тестів друкує response body | Прибрати секрети/зайві payload із джерела логів до дозволу upload TRX або traces; перевірити синтетичними маркерами секретів |
| ARC-GAP-004 | P1 | Order/_createdPostId роблять CRUD залежним від попередніх тестів; деякі cleanup викликаються після assertion без finally | Незалежні fixtures й облік лише власних ресурсів, cleanup без маскування первинного падіння |
| ARC-GAP-005 | P1 | CI й репортер не включають новий Finmore, класифікація SuiteLabel не знає E2E | Єдине узгоджене зіставлення category/target/типу/ID, загальні правила фільтрації, без подвійного виконання E2E як UI |
| ARC-GAP-006 | P1 | Артефакт test-results зараз містить report.md/baseline/telegram-summary, а не TRX; кнопка Download Report за fallback веде на HTML artifact | Окремий дозволений TRX artifact та його реальний artifact-url для Telegram; приватність/доступ — у межах GitHub, без публікації raw-результатів |
| ARC-GAP-007 | P1 | Статуси PASSED/BROKEN/NO TESTS, conditional Not Executed, history/dynamics і кнопки Full Report/Failures відрізняються від обов’язкового шаблону скіла | Явно погодити адаптацію шаблону; не видаляти попередній формат мовчки |
| ARC-GAP-008 | P1 | Workflow має job timeouts і retention, але немає керованих inputs, унікальність TRX лише group-local, параметри matrix не підтримуються | Перевірені inputs, manifest звітів, шляхи run/attempt/job/target/browser; workers default 1 |
| ARC-GAP-009 | P2 | Немає спільного failure-diagnostics lifecycle; categories й CaseId стандартизовані не в усіх наборах | Мінімальний shared helper, дозволені screenshots до teardown, traces лише окремим opt-in; поступова стандартизація метаданих |

## 4. Звітність і CI/CD: що вже працює в коді, що не підтверджено

### Runner і TRX

Поточні команди та пакет Microsoft.NET.Test.Sdk відповідають VSTest. Перемикача MTP/global.json немає; попередній локальний запуск також був VSTest. Зберегти runner та TRX logger. У .NET 10 опції залежать від runner; поточний default — VSTest: [Microsoft dotnet test](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test).

Парсер читає стандартний TRX, забороняє DTD, рахує результати, відзначає missing/corrupt reports і невідомі outcomes, повертає failure для неповного набору та 0 тестів. Це слід повторно використати. Наявні regression-тести репортера — актив, а не підстава будувати новий формат.

Суттєві обмеження:

- У CI завантажуються зведення й HTML, сирий TRX навмисно не входить до artifact. Тому наявний Download Report не задовольняє вимогу скіла «артефакт TRX».
- TRX NotExecuted, Skipped, Ignored спочатку мапляться в спільну категорію; RunStatistics окремо виділяє NotExecuted за сирим outcome. Треба перевірити, що конкретний adapter надає достатню семантику для розрізнення «пропущено» й «не запускався». Якщо ні — «—» та пояснення замість вигаданого розподілу.
- Job result, build/runner failure, report upload та cancellation мають бути окремими вхідними фактами повідомлення; статистика тестів не може підміняти статус виконання workflow.
- Наявні різні каталоги груп не конфліктують у теперішньому послідовному job. Проблема виникне при повторних локальних/майбутніх parallel/matrix-запусках; план має попередити це, не приписуючи вже доведений race.

### GitHub Actions

Позитивне: є ручний trigger, мінімальні permissions, persist-credentials=false, коректний Playwright install шлях для net10.0, timeout, продовження наступних груп після тестового failure, окремі publish/telegram jobs, artifact-id/url та retention 14 днів. Немає pull_request_target і schedule. Fork PR пропускають весь tests job — тобто наразі для них немає навіть окремого build/unit.

Немає керованого dispatch: environment/browser/suite/workers. Push не обмежено main. Артефакти завантажуються за !cancelled(), не always(); cancellation може залишити часткові результати без upload. Початкові невдалі test steps не мають continue-on-error, тож tests job лишається failed — це потрібно зберегти. Не можна заявляти, що репортинг наразі приховує exit code; цього не виявлено.

Для майбутнього workflow ручні inputs мають бути choice/allowlist й передаватися через env, а не вставлятися без перевірки в shell; див. [GitHub workflow inputs](https://docs.github.com/en/actions/how-tos/write-workflows/choose-when-workflows-run/trigger-a-workflow). Артефакти мають реальні імена/URL/retention за [GitHub artifacts](https://docs.github.com/en/actions/tutorials/store-and-share-data). Наявні actions не оголошуються застарілими без окремої перевірки; при реалізації перевірити підтримувані версії та зафіксувати перевірені references, бажано commit SHA.

### Telegram та публікація

У коді є HTML escape, обмеження довжини, timezone Europe/Kyiv, динамічні лічильники, 10-сегментний індикатор, перевірка URL і dry-run. Є окремі тести формату/доставки, без необхідності реального Telegram для перевірки. HttpClient має спільний обмежений timeout; автоматичного retry sendMessage немає. Retry не можна додавати сліпо: після неоднозначного timeout можливе дублювання повідомлення.

Поточний шаблон відрізняється від обов’язкового для цього скіла: PASSED замість SUCCESS, BROKEN як підсумковий статус, інший divider, умовне відображення Not Executed, додаткова history/dynamics, варіанти HTML-кнопок. Пропозиція — узгодити точний шаблон v1.1, зберігши потрібні користувачу можливості лише явно погодженими опціями. Основні блоки/порядок/emoji/лічильники/дві окремі URL-кнопки не спрощувати.

Обов’язкові кнопки для пропонованого CI-профілю: «📥 Download Report» → реальний TRX artifact-url та окремим рядком «🔗 GitHub Actions» → run URL. Якщо TRX недоступний: Report unavailable та тільки валідна Actions-кнопка. Не робити нову загальнодоступну вебсторінку. Існуючий Pages publisher лише опційний, керований PUBLISH_TEST_REPORTS; чи ввімкнений він у GitHub — невідомо.

## 5. Запропонована логічна структура

Зберегти один основний тестовий .csproj та tools/TestReporting з його тестами. Зберегти назву `Action/` і вже наявні site-specific каталоги; не виконувати косметичну міграцію всього репозиторію.

```text
Config/                    існуючий код + мінімальні валідовані options усіх цілей
Core/Fixtures/             лише спільні options/lifecycle/дозволена діагностика
Pages/<target>/            поточні PageObjects; групування поступово при змінах
Components/<target>/       повторно використовуваний UI
Action/<target>/           лише потрібні business sequences, не assertions
Api/Clients/, Api/Models/   типізований WordPress-клієнт/DTO, поступова адаптація
TestData/                  наявні моделі + потрібні builders/ownership/cleanup
Tests/                     поточні fixtures; логічні UI/API/E2E через метадані
Tests/Assertions/          лише реально повторювані бізнес-перевірки
tools/TestReporting/      існуючий TRX/parser/notification tool; без нового HTML
.github/workflows/        безпечний CI з ручними inputs та artifact-first
```

Це логічна ціль, не вимога створити порожні каталоги. Вкладені Framework/Infrastructure/BasePage/IRepository/DI-контейнери, нові пакети чи додатковий solution не потрібні. API-клієнт переносити тільки разом із потрібним DTO/cleanup-рефакторингом, без зміни підтвердженого контракту.

## 6. План реалізації та критерії готовності

| Етап | Зміни / орієнтовні файли | Критерії готовності |
|---|---|---|
| P0 — політика запуску та логів | `Config/*`, `.github/workflows/tests.yml`, `Action/Clicker.cs`, README; матриця target/environment/operation | У CI немає production URL/opt-in; жодного мовчазного fallback зі stage на prod; недозволений host/operation відхиляється до HTTP/UI-дії; secrets не потрапляють у тестові повідомлення/винятки. Профіль read-only відрізняється від дозволених auth/write |
| P1 — відтворюваний локальний запуск | `global.json`, існуючі options/fixtures, локальні конфігураційні тести | Узгоджений .NET 10 SDK та VSTest; прямі пакети без невмотивованого upgrade; Chromium/headless, workers=1; один спосіб задати browser/timeout/worker із валідацією; локальний HEADED=1 або наявний еквівалент; окремі секрети на target |
| P2 — ізоляція API та тонкі helpers | `Tests/ApiTestBase.cs`, `CrudTests.cs`, релевантні TestData, `PostsApiComponent` / нові DTO, Clicker | Кожен read/update/delete тест сам готує власний ресурс і запускається окремо; немає залежності від Order; cleanup у finally/teardown виконується при assertion failure; не видаляються чужі ID; унікальний marker; контексти/responses звільняються. Performance-пороги не змінюються |
| P3 — єдиний контракт відбору й результатів | Categories/CaseId/Priority, `tools/TestReporting/*`, його тести, workflow | Finmore враховано; UI/API/E2E/Unit відображають фактичний запуск; немає дублювання E2E в сумарних UI-числах; All не додає suite-фільтра; недоступні для All обов’язкові середовища блокують preflight, а не замінюються prod чи мовчазно пропускаються; звіти мають унікальні run/attempt/job/browser шляхи |
| P4 — CI та Telegram | `.github/workflows/tests.yml`, наявні TelegramFormat/links/delivery tests, README | Ручні inputs працюють; PR-код не отримує privileged secrets; artifacts завантажуються після success/failure, по можливості cancellation, через always() з короткими timeouts; початковий test exit code зберігається; один aggregator/notification; точний погоджений шаблон, дійсні дві кнопки або Report unavailable |
| P5 — діагностика та передача | Точковий failure helper, .gitignore, docs | Безпечні screenshots до закриття контексту, секретні області виключені; traces лише окремим opt-in і ніколи автоматично з auth-секретами. Матриця перевірок і список known limitations; передача Implementer та Reviewer |

Залежності: P0 перед будь-якими live-запусками/публікацією TRX; P1 перед універсалізацією параметрів; P2 перед збільшенням паралельності API; P3 перед matrix/агрегацією; P4 спирається на погоджені рішення щодо звітів і шаблону. Спочатку Chromium/1 worker, browser matrix і 2/4 workers — тільки після підтвердженої ізоляції відповідних наборів. API у matrix запускається один раз.

### Пропонований контракт CI

- Ручний workflow_dispatch: environment=STAGE для Premier/WordPress (ARC-DEC-002), лише з реальними погодженими allowlist; поточний Finmore зберігає статус дозволеного локального демо; browser=Chromium, надалі Firefox/WebKit/All за потреби; suite=All/Smoke/Regression/UI/API/E2E; workers=1/2/4 із готовністю набору до паралельності. All — без suite/category-фільтра й не дозвіл на prod/write. За відсутності потрібних цілей preflight дає зрозумілу помилку, а не зелений запуск із нулем виконаних тестів.
- PR, включно з fork: build, локальні unit та лише окремо погоджений read-only smoke без секретів. Не запускати PR-код з правами environment secrets, навіть для branch PR, без явно затвердженої довіреної межі.
- Push до main: погоджений safe Smoke; доки немає дозволених стендів, build/unit замість live-сценаріїв з production fallback. Назва фактичної default branch потребує перевірки перед зміною тригерів.
- Auth/write API та профілі з credentials: лише явний дозволений запуск на тестових цілях із відокремленими permissions/даними. Погодження архітектури не означає дозвіл створювати чи видаляти записи.
- Schedule не додавати; не вводити нову платну інфраструктуру.
- Основний артефакт — фактичний дозволений TRX та погоджена безпечна діагностика; retention залишити 14 днів. Не завантажувати все `results/**` до усунення витоків. Без доступного безпечного TRX повідомляти відсутність звіту, а не підставляти HTML як його еквівалент.
- Existing HTML/Pages: зберегти код, не розвивати в цій задачі; у пропонованому стандартному CI-профілі публікацію вимкнути за замовчуванням. Якщо чинна публікація важлива, погодити окреме збереження її opt-in шляху до зміни workflow.

## 7. Верифікація після погодження

1. Статичний diff, secrets/PII-аудит, правильність links, YAML й actionlint за наявності; inputs → env/options/filter за allowlist, SDK/пакети за реальним графом без сліпого оновлення.
2. Локальні unit/synthetic перевірки options, cleanup, TRX/parser/Telegram: success, warning/skipped, failed, technical broken, build failure, 0 tests, missing/corrupt TRX, missing artifact/upload failure, Telegram failure, cancellation. П’ять категорій взаємовиключні; невідома семантика не перетворюється на довільні числа.
3. Контрольний шаблон: 72 Passed + 1 Not Executed із 73 → 98.6%, WARNING, 10 зелених сегментів при округленні. HTML escaping, ліміт повідомлення, обидві кнопки окремими рядками; без доступного artifact тільки Actions та Report unavailable.
4. Збірка net10.0 та цільові локальні тести лише змінених шарів. Live UI/API smoke — тільки в окремо дозволеному середовищі/обсязі. Сторонню регресію не запускати.
5. Синтетичний notification preview без sendMessage; живий workflow/Telegram — лише за окремим дозволом. Перевірка Linux runner, GitHub Environments та artifact download до оголошення інтеграції робочою.
6. Передача структури й правил Automation Test Implementer, diff/доказів — Automation Code Reviewer. Бізнес-кейси Finmore, їхні погодження й індивідуальні блокери зберігаються.

## 8. Питання для погодження

| ID | Рішення / питання | Рекомендація | Альтернатива та вплив | Статус |
|---|---|---|---|---|
| ARCH-Q-001 | Чи погоджуєте поступовий план P0–P5 зі збереженням одного основного проєкту, поточного runner й поетапною перевіркою без зміни бізнес-очікувань? | Погодити; спочатку політика запуску/логів, потім спільні опції й незалежність даних | Обмежитися P0–P1 зараз; решту відкласти. Повна перебудова дорожча й не обґрунтована цим аудитом | Погоджено: «поступово»; ARC-DEC-001 |
| ARCH-Q-002 | Які реальні непродуктивні URL дозволені для Premier Online та WordPress? Finmore вже підтверджений як локальне демо; це повторно не уточнюється | Надати TEST/STAGE URL без секретів; до цього не запускати live Premier/WordPress у новому CI-профілі | Поки build/unit та погоджений demo read-only smoke; реальні інтеграційні перевірки залишаться відкладеними | Перевірено .env.stage: BASE_URL=https://www.premieronline.com збігається з ProductionHosts; окремого WordPress URL немає. Конфлікт STAGE/production відкритий; ARC-DEC-004 |
| ARCH-Q-003 | Чи погоджуєте політику подій: manual із параметрами, PR build/unit без секретів, push main safe Smoke після підготовки середовища, без schedule? | Так; live smoke тільки на дозволених demo/test/stage, решта не fallback на prod | Лише ручні live-запуски, PR/main — build/unit. Менше автоматичного UI-покриття, менше залежності від зовнішніх сайтів | Погоджено: «так»; ARC-DEC-003 |
| ARCH-Q-004 | Чи погоджуєте TRX як основний CI artifact, зберігши наявні HTML/Pages як необов’язкову можливість без автоматичної публікації у стандартному профілі? | Так; код HTML/Pages не видаляти, новий HTML/сервер звітів не створювати, artifact-кнопку вести на TRX | Зберегти чинний opt-in HTML/Pages CI-шлях додатково; потрібно окремо узгодити його умови та посилання, не підміняючи TRX | Погоджено: «так» у відповіді на другий пункт попереднього повідомлення; ARC-DEC-005 |
| ARCH-Q-005 | Чи погоджуєте приведення Telegram до точного шаблону скіла v1.1 замість чинного PASSED/BROKEN та Full Report/Failures? | Так: SUCCESS/WARNING/FAILED/CANCELLED, п’ять лічильників, незмінний порядок блоків, 10 сегментів, Download Report (TRX) та Actions окремими рядками | Зберегти чинний формат за вашою явною вказівкою; це буде зафіксованим відступом від скіла. Без відповіді формат не змінюється | Очікується |

## 9. Погоджені рішення та залишкові залежності

Джерело ARC-SRC-015: відповідь користувача «1. поступово; 2. STAGE; 3. так». Відповідь не стосується ARCH-Q-004/005 і не визначає URL стендів.

| ID | Погоджене рішення | Зв’язки |
|---|---|---|
| ARC-DEC-001 | Поступове вдосконалення за планом P0–P5, зі збереженням основного проєкту й runner; починати з політики запуску та конфігурації | ARCH-Q-001 |
| ARC-DEC-002 | Цільове середовище Premier/WordPress — STAGE. За подальшою вказівкою перевірено .env.stage: адреса Premier збігається з ProductionHosts, окремого WordPress URL немає; production-хости не стають дозволеними STAGE-цілями | ARCH-Q-002; ARC-GAP-001/002 |
| ARC-DEC-003 | Погоджено manual із параметрами, PR build/unit без секретів, push main safe Smoke після підготовки дозволеного середовища; schedule не додавати | ARCH-Q-003 |

Джерело ARC-SRC-016: відповідь користувача «1. вони є в env.stage; 2. так» на попереднє уточнення URL / ARCH-Q-004 / ARCH-Q-005. Другий пункт погоджує TRX/HTML, а не третє невідповідане питання Telegram.

| ID | Погоджене рішення / спостереження | Зв’язки |
|---|---|---|
| ARC-DEC-004 | Користувач вказав шукати адреси в env.stage. Локально є .env.stage; з нього вибірково прочитано лише URL-налаштування, без виводу секретів. BASE_URL=https://www.premieronline.com збігається з ProductionHosts у Config/environments.json; окремого WordPress URL у файлі не знайдено | ARC-SRC-016; ARCH-Q-002; ARC-GAP-001/002 |
| ARC-DEC-005 | Погоджено TRX як основний CI-артефакт; HTML/Pages зберігаються необов’язковими, без автоматичної публікації в стандартному профілі | ARC-SRC-016, п. 2; ARCH-Q-004 |

Статус усього плану залишається «Очікує погодження». Відкриті лише:

1. Конфлікт STAGE/production: сам файл .env.stage існує, але не доводить наявності окремого STAGE. Рекомендація — поки обмежити Premier/WordPress build/unit, без live-запусків; альтернатива — надати фактичні непродуктивні URL. Не знімати production-захист і не змінювати ProductionHosts заради проходження stage policy.
2. ARCH-Q-005: зміна Telegram на точний шаблон скіла ще не погоджена. Рекомендація — погодити; альтернатива — явно зберегти поточний формат як відступ від скіла.

Код і workflow не змінювалися, HTTP/UI-звернень до адрес із .env.stage не виконувалося. Повторно погоджувати поступовий підхід, політику подій і TRX/HTML не потрібно.

Погодження архітектури саме по собі не запускає GitHub workflow, Telegram або змінювальні UI/API-операції. Після уточнень оновлювати лише залежні частини плану.


## 10. Оновлення після повного тестового прогону

Користувач згодом доручив запустити всі тести та окремо підтвердив https://dev.emeli.in.ua як дозволений тестовий WordPress-стенд зі створенням/зміною/остаточним видаленням лише власних тестових записів. Це знімає невизначеність дозволу для цього WordPress-набору, але не є перейменуванням dev на STAGE і не змінює конфігурацію майбутнього CI.

ARC-DEC-006: дозволено вказаний WordPress-набір у межах власних тестових даних; фактично 20 Passed. Premier STAGE залишається заблокованим production URL. [Повний прогін](../verification/full-test-run-2026-12-20.md): 138 Passed / 18 Failed серед 156 унікальних результатів. Із failed: 15 Premier SetUp-конфліктів, 2 Finmore-невідповідності погодженим правилам і 1 підтверджений зовнішній дефект DemoQA. Архітектуру та формат Telegram під час перевірки не змінювали.

## 11. Реалізована workflow-частина

За наступним прямим запитом користувача «зміни Workflow» впроваджено inputs/фільтри/Finmore/TRX artifacts, безпечні PR/main paths та новий CI-профіль Telegram за скілом. Legacy/local формат збережено. Чинний Premier PROD підтриманий лише як ручний opt-in відповідно до окремого уточнення користувача, не автоматично на push/PR. [Зміни, перевірки та remote-блокери](workflow-update.md). Це виконання workflow-частини плану, не заява про завершення всіх P0–P5 або про готовність ще не наданого STAGE.
