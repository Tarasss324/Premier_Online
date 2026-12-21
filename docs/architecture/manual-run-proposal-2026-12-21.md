# Узгодження конфігурацій ручного запуску

Статус: погоджено користувачем («перейдемо на готові профілі запуску»); реалізація та актуальні профілі — [run-profiles.md](run-profiles.md). Дата: 2026-12-21. Нижче збережено підстави й початковий погоджений план.

## Підтверджена причина WordPress #22

Run 50766553047, SHA 93d62d7cd127b0758e83c238f586e6aedb324787: target=WordPress, suite=All, environment=STAGE, allow_operations=false. Перша policy validation відмовляє на Invoke-Tests.ps1:38; credentials, build, browser install і тести не виконуються. Telegram success означає тільки доставку сповіщення. Нового live run або API POST не виконано.

Локально відтворено обидва варіанти з -ValidateOnly: без AllowOperations exit 1, з AllowOperations exit 0. Це перевірка політики, не перевірка credentials/доступності WordPress.

## Коренева проблема моделі workflow

- Доступні choice-значення не означають, що їхній довільний перетин допустимий. Наприклад WordPress+UI і DemoQA+E2E не мають підтримуваних тестів.
- All+STAGE/default false operations у поточному стані не є готовим профілем: All може включати Premier/WordPress, яким потрібні дозволи; Premier не має реального non-production STAGE у налаштуваннях.
- Згода користувача на власний WordPress CRUD уже зафіксована, але UI щоразу окремо вимагає прапорець. Для фіксованого погодженого dev-стенду це повторне підтвердження, яке користувач пропускає.
- Site credentials та GitHub Environment — окремі передумови, не задані вибором target. У run #22 їхня готовність не перевірялась.
- Browser не потрібен WordPress API/Unit; environment визначає Premier та GitHub scope secrets, але не перенаправляє URL інших сайтів. Поточна форма цього зв’язку не показує.

## Негайний запуск без змін коду

Новий Run workflow: main → target=WordPress → suite=All (або API) → allow_operations=true. Для цього target allow_production не потрібен. Далі можуть виявитися окремі проблеми WP credentials або доступності API; попередній аудит мав timeout на dev-стенді, поточну доступність не перевіряли.

## Рекомендований план для погодження

1. Замість незалежного вибору target/suite/environment — один choice `profile` із явно дозволеними комбінаціями. Приклади: WordPress-All, DemoQA-All, Finmore-All/Smoke/UI/E2E, Unit; потрібні Premier-STAGE/PROD варіанти додаються тільки з визначеними цілями та дозволами. Для потрібних окремих regression/smoke обсягів профілі задаються явно; тестові сценарії та assertions не змінюються. Browser/workers/Telegram залишаються параметрами. Точний список береться з наявних suite/categories, нові тести не вигадуються.
2. Профілі, prerequisites, URL policy та GitHub Environment задаються централізовано. Workflow choices перевіряються на відповідність каталогу; локальний runner використовує той самий profile resolver. Не створювати кілька розбіжних workflow.
3. Погоджений WordPress dev-профіль виконує лише існуючі owned-data CRUD на чинному фіксованому dev URL без повторного глобального allow_operations. Подальші нові hosts/операції потребують окремого погодження. Production opt-in залишається обов’язковим для Premier PROD; нові production цілі не додаються.
4. Unit — рекомендований готовий default. Не представляти Premier STAGE та загальний All як готові, доки немає відповідного стенду/повного набору передумов. Семантику All не змінювати: не виключати неготові сайти мовчки і не оголошувати частковий прогін повним. Повний All-профіль вмикається після готовності всіх його цілей.
5. Preflight до setup перевіряє лише залежності профілю й дає конкретний діагноз: configuration blocked, credentials missing, connectivity failed або test failure. Після build тестовий failure зберігає HTML і diagnostics; ранній blocked-профіль не показувати як набір Failed тестів, які не виконувались.
6. Перевірка: негативні/позитивні профілі локально без мережі; потім дозволений WordPress dev health/owned CRUD і manual CI після окремої команди. Не вимикати перевірки глобально, не підміняти STAGE production, не змінювати очікування під наявні продуктові дефекти.

## Критерії прийняття

Кожен пункт нового profile dropdown відповідає визначеному сайту, набору, environment і політиці. Локальний/CI фільтр збігається. Не потрібні credentials інших систем. Unit/API не встановлюють браузер. При браку фактичного доступу/credentials є конкретна відмова, не green 0 tests. Усі наявні бізнес-кейси збережені, All не скорочено приховано. Реальна доступність зовнішніх систем і успіх assertions не гарантуються самим виправленням workflow.

Погодження переходу на profiles, default Unit і усунення повторного operations checkbox для раніше дозволеного WordPress dev отримано. WordPress public health GET при реалізації повернув HTTP 200; профіль залишено. Premier та загальний All прибрано з вибору; тестові кейси збережені. Commit/push не входять у поточний етап.
