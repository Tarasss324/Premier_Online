# Перевірка ручних конфігурацій — 2026-12-21

Історичні результати старого контракту. Актуальний runner/workflow використовує [готові профілі](../architecture/run-profiles.md); наведені нижче старі CLI-параметри більше не підтримуються.

## Підтверджені CI-результати

- Finmore #20, run 50762441806, commit 6643a20: target Finmore, suite All, environment STAGE, INPUT_ALLOW_OPERATIONS=false. Validate inputs and target policy — failure; build/browser/tests — skipped. Причина з логів: вимога AllowOperations. Safe diagnostics upload — success; Telegram success означає успішне сповіщення, не успіх тестів. Перевірка credentials ще не виконувалася.
- Finmore #18, run 50755346176, commit 9657d37: той самий operations gate, INPUT_ALLOW_OPERATIONS=false; тести не запускалися.
- DemoQA #17, run 50754767226: success.
- Останній push #19, run 50761994786, commit 6643a20: success. Це safe automatic profile, не повний Finmore auth.

Логи прочитано через GitHub connector, виведено лише потрібні статуси та назви параметрів без значень credentials. Нових CI runs або повторів не запускали.

## Виправлення

1. Config/sites.json: RequiresOperations=false лише для погодженого фіксованого локального демо Finmore. Підстава: product-analysis.md DEC-001/SRC-008 — користувач підтвердив локальне демо та дозволив запуск auth-кейсів. Це усуває повторне підтвердження; адреса сайту, набір тестів, credentials та захист production не змінюються. DemoQA вже мав таку поведінку. Premier/WordPress і далі потребують allow_operations.
2. Повідомлення operations gate містить target/suite, точний workflow input allow_operations і локальний параметр -AllowOperations.
3. Виявлено окремий баг Premier/All+STAGE без PREMIER_STAGE_URL: Uri.TryCreate отримував null і PowerShell обирав неправильне перевантаження (Cannot convert argument relativeUri). Додано явну перевірку відсутнього рядка та string cast; тепер повідомлення вимагає PREMIER_STAGE_URL і дозволений non-production host. Production не підміняє STAGE.
4. Додано два regression Unit: Finmore preflight без operations checkbox із синтетичними локальними ключами; відсутній Premier STAGE URL зі зрозумілим повідомленням замість помилки overload. Наявне очікування RequiresOperations для Finmore актуалізовано.

## Параметри для наявних наборів

| Target / suite | allow_operations | allow_production | Обов’язкова конфігурація |
|---|---|---|---|
| Finmore: All/Smoke/Regression/UI/E2E | false достатньо | Не потрібен | FINMORE_USER_EMAIL + FINMORE_USER_PASSWORD; для All/Regression/UI також FINMORE_ABSENT_EMAIL |
| DemoQA: All/Regression/UI | false достатньо | Не потрібен | Секрети сайтів не потрібні |
| WordPress: All/Regression/API | true | Не потрібен | WP_USER + WP_APP_PASSWORD; чинний dev API має відповідати |
| Premier: All/Smoke/Regression/UI, STAGE | true | false | Чинний PREMIER_STAGE_URL у stage allowlist та TEST_USER_EMAIL/PASSWORD |
| Premier: ті самі suite, PROD | true | true | Лише раніше дозволений production обсяг та TEST_USER_EMAIL/PASSWORD; цією перевіркою живих PROD-запитів не виконано |
| Будь-який target + Unit | false достатньо | Не потрібен | Target не застосовується; секрети сайтів не потрібні |
| All | Залежить від suite | Потрібен лише для вибраного Premier PROD | Перетин: All+API — WordPress; All+E2E — Finmore; All+Unit — спільні Unit; All+All включає всі системи |

Непідтримувані поєднання (наприклад WordPress+UI, DemoQA+E2E, Premier+API) відхиляються до виконання. Підтримувані browser: chromium/firefox/webkit, workers: 1/2/4. Environment визначає лише Premier й не змінює фіксовані URL інших систем.

Premier STAGE досі не готовий: немає дозволеного non-production host у поточній конфігурації. Зміна повідомлення про помилку не створює реального стенду. Для WordPress попередній аудит зафіксував timeout на підготовчому POST; live доступність тепер не переперевірялася. Раніше відомі Finmore AUTH-005/021 та заблоковані AUTH-кейси не змінювалися і не перезапускалися.

## Фактична локальна перевірка

- 104 сценарії preflight: усі 26 підтримуваних target/suite × STAGE/PROD × operations false/true. На першій ітерації 8 відмов STAGE виявили overload bug; після виправлення повторено ці 8, усі дали очікувану відмову конфігурації.
- 36 додаткових сценаріїв: чотири сайти × три браузери × три значення workers, з готовими синтетичними ключами та потрібними прапорцями.
- 8 негативних сценаріїв: невідомий target, три несумісні target/suite, два відсутні production opt-in, невідомий browser, workers=8.
- Підсумок: **148/148 очікуваних результатів**: 108 validated, 24 operations rejection, 8 stage rejection, 3 incompatible, 1 unknown target, 2 production rejection, 1 browser rejection, 1 workers rejection. Це preflight, не виконані продуктові тести. Синтетичні значення не передавалися сайтам.
- **73 основні Unit Passed**, build успішний. Reporter не змінювався і повторно не запускався.
- Actionlint 1.7.7 і git diff --check — успішно.
- Матриця без секретів: results/configuration-check-20261221/matrix.json (локальна, gitignored).

Зміни локальні; commit/push і новий live workflow не виконані. До публікації нові ручні GitHub запуски все ще використовують стару вимогу Finmore. Re-run jobs існуючого run прив’язаний до старого SHA; після push слід створити новий Run workflow з актуальної main.
