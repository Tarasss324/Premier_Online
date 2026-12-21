# Готові профілі запуску

Статус: **погоджено користувачем і реалізовано локально**, 2026-12-21. Новий CI ще не запускався; commit/push не виконані.

## Що доступно у Run workflow

| Profile | Сайт / scope | Потрібні site settings | GitHub Environment | Discovery основного проєкту |
|---|---|---|---|---|
| Unit (default) | Спільні локальні Unit | Немає | CI | 89 |
| WordPress-All | Усі WordPress API на погодженому dev URL | WP_USER, WP_APP_PASSWORD | STAGE | 20 |
| DemoQA-All | Усі звичайні DemoQA UI | Немає | STAGE | 16, включно з наявним Explicit |
| Finmore-All | Усі Finmore UI/E2E | FINMORE_USER_EMAIL, FINMORE_USER_PASSWORD, FINMORE_ABSENT_EMAIL | STAGE | 30 |
| Finmore-Smoke | Наявні Finmore Smoke | FINMORE_USER_EMAIL, FINMORE_USER_PASSWORD | STAGE | 3 |
| Finmore-UI | Finmore UI | FINMORE_USER_EMAIL, FINMORE_USER_PASSWORD, FINMORE_ABSENT_EMAIL | STAGE | 29 |
| Finmore-E2E | Finmore E2E | FINMORE_USER_EMAIL, FINMORE_USER_PASSWORD | STAGE | 1 |

Discovery не є результатом виконання; Explicit не ввімкнено автоматично. Reporter Unit запускаються додатково один раз і входять у фактичний summary. Однакові за покриттям All/Regression/API/UI aliases не дублюються в dropdown: WordPress-All покриває поточний API/Regression, DemoQA-All — поточний UI/Regression, Finmore-All — поточний Regression. Бізнес-кейси, очікування, категорії та чинні блокери не видалялися.

GitHub Environment STAGE є scope для наявних Secrets/Variables/approvals. Він не змінює фактичні адреси сайтів: WordPress DEV, DemoQA/Finmore DEMO. Його визначає профіль, користувач більше не поєднує target/suite/environment вручну.

Окремих allow_operations/allow_production немає. WordPress-All містить погодження лише для чинного dev URL, записаного як ApprovedOperationsUrl; resolver порівнює його з Config/sites.json. Зміна цільової адреси без оновленого погодження відхиляється. Runner не дозволяє Premier/production profiles. Код TestEnvironment та production safeguards збережено.

## Що прибрано з вибору

- Premier STAGE — немає готового дозволеного non-production стенду.
- Premier PROD — production не входить у готовий набір профілів.
- Загальний All — вимагав би всіх систем, включно з неготовим Premier; його не замінено частковим прогоном.
- Довільні та несумісні target/suite поєднання; непотрібні operations/production прапорці.

Premier-тести та env-файли не видалялися. Повторне додавання профілів потребує готової цілі, явного дозволу, перевірки prerequisites та відповідного нового запису. All не можна відновлювати з прихованим виключенням тестів.

## Єдиний контракт

Config/run-profiles.json визначає профілі, filters через чинні категорії, GitHub Environment, фактичний environment label і погодження owned-data operations. Config/sites.json залишається каталогом сайтів. Get-TestProfile у Test-RunPlan.psm1 розв’язує профіль через наявний Get-TestRunPlan. Статичний choice workflow перевіряється Unit-тестом на точний збіг із каталогом.

Workflow: `prepare` (без secrets/SDK/network) → `tests` у resolved GitHub Environment → `telegram`. Prepare потрібен, щоб визначити job-level Environment до отримання секретів; іншого workflow/runner/пакетів не додано. PR як і раніше запускає Unit, push main — Unit + гостьовий AUTH-019 (службове ім’я CI-Smoke, не ручний профіль).

Перед CI setup перевіряються лише вибрані credentials та public connectivity. Перевірка доступності — один GET без site credentials і redirects, timeout 15s; очікується HTTP 2xx. Вона не перевіряє право CRUD чи коректність бізнес-функцій. Unit не звертається до сайтів. Нестача даних/недоступність сайту дає конкретний early failure, а не вигаданий результат тестів.

Secrets передаються тільки manual-крокам і лише для відповідного профілю; Unit/PR/push не отримують site credentials. Готовність реальних CI Secrets/Variables не підтверджена цим етапом: connector не надає їх інвентар, gh CLI відсутній. Відсутні ключі будуть явно названі preflight без значень.

## Локально

Початкова підготовка: restore основного проєкту та tools/TestReporting.Tests. Скрипт збирає обидва проєкти; -NoBuild використовує готові збірки. Для UI потрібен установлений Playwright browser.

```powershell
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile WordPress-All
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile Finmore-E2E -PlanOnly
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile DemoQA-All -Browser chromium -Workers 1
pwsh -NoProfile -File tools/ci/Invoke-Tests.ps1 -Profile WordPress-All -ValidateOnly -CheckCredentials -CheckConnectivity
```

Без Profile вибирається Unit. PlanOnly не завантажує credentials, не збирає проєкт і не звертається до сайтів. ValidateOnly перевіряє політику; CheckCredentials/CheckConnectivity додають відповідні перевірки. Під час звичайного локального live-запуску вони виконуються перед тестами. Локальні credentials: process env понад .env, завантажуються лише потрібні ключі. Старі -Target/-Suite/-Environment/-AllowOperations/-AllowProduction відхиляються через строгий parameter binding.

Повтор створює results/local/<run>-<profile>-<browser> з raw TRX/console і report/index.html, report.md, telegram-summary.json, diagnostics.log. Початковий exit code зберігається. Локальний запуск не надсилає Telegram. HTML містить профіль, сайт і suite; у CI names/artifacts містять resolved profile. Формат повідомлення Telegram та автономний HTML збережено.

## Фактичні перевірки цієї реалізації

- Build root/reporter успішні; 89 основних Unit і 75 reporter Unit Passed.
- 63/63 profile × browser × workers preflights та prepare outputs перевірені зі синтетичними ключами без мережі: results/run-profiles-20261221/preflight.json.
- Негативні профілі All/Premier-STAGE/Premier-PROD/WordPress-UI/Invented та старі CLI params відхиляються до виконання. Синтетичний 503 класифікується connectivity failure, Unit не робить HTTP.
- Discovery всіх семи профілів непорожній; кількості в таблиці. Весь бізнес-код збережено, нових skip/retry чи змін assertions немає.
- Public WordPress health: GET posts?per_page=1 HTTP 200, потім новий public connectivity preflight до dev namespace успішний. Записів не створювали, credentials не надсилали; автентифікацію/CRUD цим не підтверджено.
- Default local Unit runner: **164 Passed**, Incomplete=False, exit 0; results/local/20261221-112333-d34e68f2-Unit-chromium/.
- DemoQA-All наскрізно: **15 Passed**, 1 Existing Explicit NotExecuted; reporter 75 Passed; разом 90 Passed із 91, exit 0. results/local/20261221-112341-fd5d9018-DemoQA-All-chromium/.
- Actionlint 1.7.7, diff --check успішні. Візуальний шаблон HTML збережено; профіль перевірений reporter-тестом та сформованим HTML.

Реальний GitHub workflow цієї ревізії, WP auth/CRUD та повний Finmore auth не запускалися. Відомі продуктові AUTH-005/021 та попередні заблоковані AUTH-кейси не змінені; готовність конфігурації не означає Passing продукту. Cross-browser live-тести не виконувалися; браузерні передумови наявних тестів (зокрема Chromium clipboard) збережені.

Після окремого commit/push треба створити новий Run workflow з main і спершу вибрати Unit. Старий run залишається доказом старої ревізії.


## Підсумкова перевірка diff

Self-review за automation-code-reviewer: бізнес-файли та assertions не змінені; немає додаткових skip/retry. Перевірено source catalog → dropdown → resolver outputs → job Environment → filters/browser → metadata/artifacts. Повторну policy validation у tests job прибрано: browser install використовує output prepare, щоб не дублювати цей вибір. Старі CLI параметри відхиляються явно; PR/push фільтри залишилися безпечними. Scope переданих site secrets обмежений профілем. WordPress approval закріплений за URL, Premier/All не мають ручного profile entry.

Додаткових виправних знахідок у локально перевіреному diff не виявлено. **Remote CI / WordPress auth-CRUD / Finmore auth: Not verified** у цій ревізії. Вони потребують окремої live-перевірки після публікації та готовності справжніх credentials. Незалежний reviewer не залучався.


## Діагностика Finmore-E2E #24

Run 50770926947 (467fea2): prepare success; tests зупинено на ранньому credentials preflight. До процесу не надійшли FINMORE_USER_EMAIL та FINMORE_USER_PASSWORD. Це не дозволяє встановити, чи вони відсутні, порожні або недоступні у scope: workflow читає secrets у tests job із GitHub Environment STAGE. Connectivity, build і продуктовий E2E не виконувались. Telegram success підтверджує доставку сповіщення.

Після цього HTML/summary uploads помилково виконалися за умовою paths success, хоча report step був skipped; це додало дві вторинні помилки No files were found. Остаточне спільне виправлення: fallback HTML/summary без SDK для ранніх відмов та upload за фактичною наявністю файлів. Звичайні/часткові звіти не перезаписуються. Деталі й 37 сценаріїв — [early-failures-2026-12-21.md](../verification/early-failures-2026-12-21.md).

Для запуску потрібно налаштувати FINMORE_USER_EMAIL та FINMORE_USER_PASSWORD як Actions Secrets на рівні доступного repository або Environment STAGE. Для Finmore-All/Finmore-UI додатково потрібна variable FINMORE_ABSENT_EMAIL. Значення не слід надсилати в чат; вони мають відповідати погодженому синтетичному демопрофілю. Саме додавання імен без правильних значень не підтверджує успішний вхід.

Цією перевіркою секрети не читали й не змінювали, CI/E2E повторно не запускали. Runtime-код профілів і бізнес-очікування не змінені. Виправлення upload локальне, не закомічене.


Поточний стан Finmore prerequisites: користувач підтвердив, що credentials ще не налаштовані. Код зберігає fail-fast та формує blocked report; реальний auth почнеться лише після налаштування відповідних Secrets/Variables. Поточна локальна регресія: 101 основний + 81 reporter Unit = 182 Passed.
