# Спільна обробка ранніх збоїв для всіх профілів

Дата: 2026-12-21. Статус: реалізовано й перевірено локально; remote CI/commit/push не виконані.

## Підтверджена причина

Finmore-E2E #24 (50770926947) та Finmore-Smoke #25 (50771608855), SHA 467fea2: prepare success, credentials preflight failure. Обидва логи називають FINMORE_USER_EMAIL і FINMORE_USER_PASSWORD. Build/tests/report generation skipped; HTML/summary upload помилково намагалися читати відсутні файли й додали вторинні failures. Авторизацію сайту навіть не виконували. Користувач підтвердив: credentials Finmore ще не налаштовані.

## Реалізовано для всіх 7 профілів

- Runner записує безпечний preflight.json: стадія configuration/credentials/connectivity та allowlisted назви відсутніх ключів. Значення й raw exceptions не копіюються. Помилка запису діагностики не підміняє первинну відмову.
- Write-BlockedReport.ps1 використовує чинний report.html, CSS, JS та його CSP hash. Працює на вже наявному PowerShell runtime без SDK, restore, build, TRX, мережі чи credentials.
- Для credentials/connectivity/SDK/build/browser failures до виконання показується «Тести не запускалися», 0 підтверджених результатів, Incomplete=true; тестові рядки не створюються. Для втрати report після спроби виконання — «Достовірні результати недоступні», кількість невідома, не стверджується, що тести не виконувалися.
- Якщо є реальний або частковий HTML/summary, fallback не перезаписує його. Генератор звичайного звіту та формат даних RunNotification збережені.
- Додано HTML/summary availability check; upload виконується лише для наявного файла. Ранні відмови більше не створюють No files were found. Safe diagnostics завжди зберігаються за доступності runner.
- При browser installation failure reporter tests не виконуються, бо початкові тести не стартували; blocked report чесно показує цю причину. При падінні вже запущених тестів reporter/звичайна звітність залишаються активними.
- Telegram отримує allowlisted reason code та key names у job outputs і додає коротке пояснення під Incomplete results. Значення, довільний raw text і синтетичні fake Failed Tests не виводяться. Primary tests job лишається failure; успішне формування звіту не скасовує failed preflight/SDK/build/browser/test step. Telegram job success означає лише доставку.

## Фактичні перевірки

- Build обох проєктів: успішно, 0 warnings/errors.
- Основні Unit: 101 Passed; reporter Unit: 81 Passed.
- Наскрізний звичайний Unit runner: 182 Passed, Incomplete=False, exit 0. Артефакти: results/local/20261221-115817-a9e0f0ba-Unit-chromium/.
- Нові Unit перевіряють missing-settings JSON для всіх 5 профілів з credentials, fallback для configuration/credentials/connectivity/sdk/build/browser/report, відсутність raw payload і фейкових тестових рядків, Telegram reason та allowlist key names.
- 37/37 застосовних profile/failure комбінацій перевірено без сайтів: sdk/build/report для всіх 7; connectivity для 6 site profiles; browser для 5 UI profiles; credentials для WP і 4 Finmore profiles. HTML, JSON summary, incomplete/zero available results і справжній CSP hash підтверджені. Артефакти: results/blocked-reports-20261221/matrix.json та підкаталоги <profile>-<stage>/.
- Приклад: results/blocked-reports-20261221/Finmore-Smoke-credentials/index.html.
- Actionlint 1.7.7 і git diff --check: успішно.

Нормальне виконання й fallback перевірені локально/синтетично. Живих auth/CRUD, GitHub rerun/dispatch або справжніх повідомлень Telegram у цьому етапі не було. Якщо checkout, prepare або сам runner/файлова система недоступні, виконання repository report script не гарантується; upload guard не очікує нестворених файлів, а workflow залишається failed/cancelled.

## Що ще потрібно для фактичного Finmore auth

Секрети неможливо замінити зміною workflow: мають бути дані чинного погодженого синтетичного демопрофілю в кожному чистому контексті.

1. GitHub repository → Settings → Environments → STAGE → Environment secrets: FINMORE_USER_EMAIL, FINMORE_USER_PASSWORD. Альтернатива — доступні repository Actions Secrets з такими ж назвами.
2. Для Finmore-All/Finmore-UI: variable FINMORE_ABSENT_EMAIL, гарантовано відсутня в погодженому fixture. Це variable, а не пароль. Finmore-Smoke/E2E її не вимагають.
3. Після налаштування й публікації змін — новий Run workflow; почати з Finmore-E2E або Smoke. Неправильні дані можуть дати реальний тестовий failure, що не маскується.

Для WordPress-All аналогічно потрібні WP_USER/WP_APP_PASSWORD. Unit/DemoQA не потребують site credentials. Дані не слід надсилати в чат. Агент не створював випадкових credentials, акаунтів, нових secret scopes чи пропусків auth-тестів. Налаштування GitHub Secrets у цьому доступі не виконане.
