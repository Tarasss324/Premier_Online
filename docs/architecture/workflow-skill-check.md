# Перевірка чинного workflow за Framework Architect v1.1

Дата: 2026-12-20. Статус: **Needs changes**. Джерело: `.github/workflows/tests.yml`, поточний `automation-framework-architect/SKILL.md`, TelegramMessage.cs та погоджений план.

`git diff --exit-code HEAD -- .github/workflows/tests.yml` повернув 0, без diff: локальних змін workflow відносно HEAD немає. Це перевірка локального Git-файлу, не підтвердження стану віддаленої default branch чи останнього GitHub Actions run.

| Вимога скіла / погодженого плану | Фактичний стан | Висновок |
|---|---|---|
| .NET 10 + NUnit/VSTest + Playwright install | Наявні | Зберегти |
| workflow_dispatch із environment/browser/suite/workers | Лише trigger, inputs відсутні | Не реалізовано |
| Finmore та погоджені типи UI/API/E2E | Тільки premier/demoqa/api/unit, Finmore відсутній | Не реалізовано |
| Справжній TRX як основний artifact | Генерується локально в job, але uploads містять зведення та HTML | Не реалізовано |
| Artifact при success/failure, унікальні job/browser/attempt шляхи | Є attempt та 14 днів retention; немає matrix/job/browser схеми; !cancelled замість always | Частково |
| PR build/unit без секретів, push main Smoke | Workflow спрацьовує на всі push; fork PR повністю пропускаються; для решти поточні секретні live-набори | Не відповідає погодженому плану |
| За замовчуванням без production | Job задає TEST_ENV=prod та ALLOW_PRODUCTION_TESTS=true | Не відповідає стандартному CI-профілю скіла |
| Telegram — один точний шаблон, Download Report → TRX та окрема Actions-кнопка | Один окремий Telegram job, але старі PASSED/BROKEN, Full Report/Failures, fallback на HTML artifact | Частково; зміна формату раніше не погоджена |
| Не маскувати failure тестів репортингом | Test steps не мають continue-on-error; наступні групи та окремі jobs зберігають статуси | Наявне; не ламати |
| Секрети й права доступу | Є secrets, contents read, persist-credentials=false, gate fork PR | Наявні часткові заходи; потрібне розділення untrusted PR і privileged jobs |

## Уточнення користувача щодо Premier

Користувач доручив виконувати попередньо заблоковані 15 Premier-прикладів на тому самому оточенні, що й решта Premier-тестів. Усі ці класи вже використовують спільний UiTestBase/TestConfig; окремого Premier-suite з іншою конфігурацією немає. Чинні .env/.env.prod та workflow використовують prod. Повторний стандартний прогін запущено саме з TEST_ENV=prod, ALLOW_PRODUCTION_TESTS=true, без зміни allowlist, ProductionHosts чи захисних перевірок. Це конкретне уточнення користувача щодо поточного ручного прогону; воно не перейменовує production на STAGE і не є погодженням автоматичного production-прогону на кожен PR/push.

Повна реєстрація має існуючий Explicit через необхідність середовища з тестовими CAPTCHA-ключами; стандартний прогін не вмикає її автоматично. CAPTCHA не обходиться, email-реєстрація не ініціюється цим виключеним сценарієм.

## Наступні зміни

За вже погодженим поступовим планом залишаються реалізувати inputs/валідацію/фільтри, Finmore, TRX artifacts, розмежування подій і середовищ; формат Telegram потребує окремого збереженого рішення перед зміною. У цій перевірці workflow, Telegram, секрети, віддалені налаштування та правила захисту не змінювалися; GitHub workflow не запускався.

Фактичний повторний Premier-запуск завершився: **14 Passed / 0 Failed**, 1 існуючий Explicit не вибраний до запуску, запису в TRX про нього немає. [Доказ](../verification/premier-current-env-2026-12-20.md). Workflow від цього не змінився.

## Подальше виконання запиту «зміни Workflow»

Попередні висновки вище описують файл **до змін**. Новий workflow реалізовано та перевірено локально: [workflow-update.md](workflow-update.md). Тепер git diff містить зміни YAML і необхідної підтримки TRX/категорій. Віддалений GitHub Actions усе ще не запускався.
