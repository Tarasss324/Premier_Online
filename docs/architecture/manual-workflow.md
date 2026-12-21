# Ручний запуск автотестів через GitHub Actions

**Історичний опис попередньої форми. Актуальний workflow використовує лише готові [профілі запуску](run-profiles.md); незалежні target/suite/environment і operations checkbox прибрано.**

Оновлення після зворотного зв’язку 2026-12-21: DemoQA не потребує allow_operations; workflow завантажує автономний index.html замість TRX artifact. Користувач погодив завантаження HTML із GitHub Actions та локальне відкриття у браузері. TRX зберігається джерелом фактичних результатів; зовнішня публікація не виконується.

Оновлення 2026-12-21: додано target All/Premier/WordPress/DemoQA/Finmore і спільний локальний запуск. Актуальна матриця та перевірки: [full-suite-integration-plan.md](full-suite-integration-plan.md). Нижче збережено опис попереднього етапу send_telegram.

Статус: **реалізовано локально; live-перевірка нової опції не виконувалася**.

## Початкова реалізація та межі зміни

У проєкті C# / .NET 10 / Microsoft.Playwright / NUnit, runner VSTest. Є один основний тестовий проєкт і окремий проєкт unit-тестів наявного репортера. Workflow `.github/workflows/tests.yml` («Автотести») уже мав workflow_dispatch із suite/environment/browser/workers, підтвердженнями операцій/PROD та спільними build/test/report/upload steps. Працюють push до main і pull_request; schedule немає. Попередній push-прогін перевірений в окремій попередній задачі — це не перевірка нової опції цього етапу.

PR виконує build і локальні Unit без секретів сайтів/Telegram; push main також гостьовий Finmore Smoke AUTH-019. Manual використовує той самий tests job, наявний Invoke-Tests.ps1, фактичний TRX, наявну генерацію summary та Telegram-job. Нова архітектура чи новий job не створювалися.

Додано лише `send_telegram`, boolean, default true, та перевірку цього прапорця в наявному Telegram job для workflow_dispatch. Push/PR поведінка, склад тестів, фільтри, browser/workers, `.env`, прямі та транзитивні залежності, Secrets/Variables/Environments, формат TRX/summary й повідомлення не змінювалися. Тести не перейменовувалися.

**Файли:**

- Змінено `.github/workflows/tests.yml`: новий input і одна додаткова умова.
- Змінено `README.md`: інструкція запуску й опція Telegram.
- Створено `docs/architecture/manual-workflow.md`: поточний аналіз, конфігурація, перевірки та обмеження.

`send_telegram=false` пропускає весь Telegram job тільки в ручному запуску. Reporter unit-тести, які використовують HTTP-заглушки, продовжують виконуватися: вони не є надсиланням справжнього повідомлення. Формування й збереження звітів не залежать від прапорця. Автоматичний push зберігає попередню політику сповіщень, оскільки в нього немає ручного input.

## Як відкрити Run workflow

Після окремої публікації погоджених змін у default branch:

1. Відкрити репозиторій на GitHub.
2. Перейти **Actions → Автотести → Run workflow**.
3. У **Use workflow from** вибрати default branch, зараз `main`.
4. Заповнити підтримувані параметри нижче. **Send report to Telegram** початково увімкнений.
5. Для live-операцій явно підтвердити дозволи; для PROD — окремо production opt-in.
6. Натиснути **Run workflow** й, за наявності чинного Environment approval, дочекатися/надати його штатним процесом GitHub.

Кнопка доступна для workflow_dispatch у default branch; потрібні права запису. Це стандартний інтерфейс GitHub, окрему вебформу не створено. [Офіційна інструкція GitHub](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/manually-run-a-workflow).

Зображення у запиті — ілюстрація. `Default` не є окремим налаштованим середовищем цього проєкту й не додавався штучно. Поточні labels/options та наявні додаткові workers/підтвердження збережені.

## Параметри

| Параметр | Тип / доступні значення | Default | Призначення |
|---|---|---|---|
| suite | choice: All, Smoke, Regression, UI, API, E2E, Unit | All | Використовує наявні NUnit-категорії. All — без suite-фільтра; семантика наявних Explicit збережена |
| environment | choice: STAGE, PROD | STAGE | Чинна Premier-конфігурація, зі збереженням GitHub Environments та host allowlist. Не переозначує власні цілі WordPress/Finmore |
| browser | choice: chromium, firefox, webkit | chromium | Передається як Playwright.BrowserName; нових браузерів/пакетів не додано |
| send_telegram | boolean | true | Надіслати одне повідомлення у дозволеному manual-run; false залишає тести та артефакти, але пропускає Telegram job |
| workers | choice: 1, 2, 4 | 1 | Наявне NUnit.NumberOfTestWorkers; Finmore зберігає NonParallelizable |
| allow_operations | boolean | false | Підтвердження live-suite з входами/створенням, зміною та видаленням лише дозволених власних даних |
| allow_production | boolean | false | Додатковий наявний opt-in для Premier PROD, якщо suite включає Premier |

Використано типізований `inputs.send_telegram`, не рядковий `github.event.inputs`, щоб значення false не трактувалося як непорожній рядок. [GitHub workflow inputs](https://docs.github.com/en/actions/reference/workflows-and-actions/workflow-syntax#onworkflow_dispatchinputs).

Усі попередні defaults збережено. STAGE URL ще потребує реальної непродуктивної адреси та відповідного allowlist; поточна назва `.env.stage` не робить його production URL тестовим. Default All/STAGE без підготовлених даних/підтверджень закономірно зупиниться в preflight. Це наявна політика, а не нове приховане переключення середовища.

## Рекомендований перший ручний запуск

Для перевірки CI-звітності без запитів до сайтів вибрати:

- Branch: main.
- suite: Unit.
- environment: STAGE; Unit не використовує Premier URL.
- browser: chromium; браузер у цьому Unit-наборі не запускається.
- workers: 1.
- send_telegram: true.
- allow_operations та allow_production: false.

Запустяться вибрані конфігураційні Unit і окремий наявний проєкт тестів репортера; загальний total включатиме обидва набори. Telegram потребує наявних токена/chat secrets, навіть коли тести локальні. Для наступного manual-run можна зняти checkbox: report/artifacts мають лишитися, Telegram job — отримати Skipped. Ці два справжні manual-run у цій задачі **не виконувалися**.

Для All або live-suite спершу забезпечити вже визначені для нього середовища/дані та увімкнути allow_operations. Для чинного Premier PROD також вибрати PROD і увімкнути allow_production. Наявна production-реєстрація не обходить CAPTCHA й лишається Explicit.

## Наявні GitHub Settings

Нових Secrets, Variables, Environments або дозволів для send_telegram не потрібно. Їхні значення не читалися й не змінювалися в цій задачі.

| Наявне налаштування | Де використовується |
|---|---|
| Secrets TEST_USER_EMAIL / TEST_USER_PASSWORD | Дозволений Premier-профіль для відповідного live-suite |
| Secrets WP_USER / WP_APP_PASSWORD | Чинний WordPress test target; лише погоджені власні дані |
| Secrets FINMORE_USER_EMAIL / FINMORE_USER_PASSWORD | Ізольований початковий демопрофіль відповідних Finmore-сценаріїв |
| Variable FINMORE_ABSENT_EMAIL | Гарантовано відсутня синтетична адреса контрольованого fixture |
| Variable PREMIER_STAGE_URL і Config/environments.json | Справжній STAGE URL та дозволений непродуктивний host |
| Secrets TELEGRAM_BOT_TOKEN / TELEGRAM_CHAT_ID | Наявний Telegram job; не змінено структуру чи область доступу |
| Environments CI / STAGE / PROD | Наявні job environments; branch restrictions/required reviewers збережено |

Якщо репозиторій уже має ці налаштування, їх не потрібно створювати повторно. Для Unit-перевірки потрібні лише права запуску/наявні Environment approvals і Telegram secrets, якщо send_telegram=true. Секрети лише рівня STAGE/PROD не стають автоматично доступними окремій Telegram-job без environment: область видимості залишена як у чинній реалізації, слід використовувати вже діючу конфігурацію доставки.

Для відсутніх налаштувань власник репозиторію:

1. Заходить **Settings → Secrets and variables → Actions** і перевіряє наявні імена; значення не публікує в коді чи чаті.
2. У **Settings → Environments** перевіряє вже налаштовані CI/STAGE/PROD та дозволену default branch. Не прибирає required reviewers заради запуску.
3. Для live-suite готує його дозволений fixture. Для STAGE вказує реальний непродуктивний URL і host allowlist; PROD не маскує під STAGE.
4. Переконується, що файл workflow із новою опцією опублікований у default branch. У цій задачі **commit/push не виконувалися** за прямою вказівкою користувача.

UI дозволяє вибрати гілку, але чинний preflight відхиляє ручні live/workflow-запуски не з default branch; Telegram додатково перевіряє ту саму довірену гілку й не надсилає повідомлень для PR/Dependabot. Ці перевірки не змінювалися.

## Звіти та обробка failure

Відкрити потрібний run у **Actions → Автотести**:

- Кроки tests job показують build/test/report/upload statuses. Фактичні лічильники — у job summary та `report.md`.
- У **Artifacts** завантажити `trx-<run>-<attempt>-<job>-<browser>` — стандартні відредаговані TRX без raw stdout, snapshots, параметрів та auth state.
- `summary-...` містить наявні Markdown і telegram-summary.json. Retention 14 днів не змінено.
- При send_telegram=true перевірити telegram job і крок Notify once. Дві наявні кнопки повідомлення мають вести саме на TRX artifact цього run та його GitHub Actions URL.
- При send_telegram=false telegram job має бути Skipped; артефакти залишаються. Це не змінює результат тестів.

Падіння tests job не блокує Telegram через status function always(), якщо це дозволений контекст і send_telegram=true. Збережені always-умови report/upload; помилки відсутнього/невалідного TRX не перетворюються на Passed. Помилка Telegram лишає окремий failed job і не змінює первинні outcomes тестів. Відсутній artifact означає Report unavailable, а не вигаданий URL. Cancellation/runner loss можуть перешкодити завершенню upload чи доставки.

Поточні формат і типи звітів, privacy-фільтрація, шаблон Telegram, підрахунок і source run/artifact URLs не змінювалися. Не додаються нові captures, повтори надсилання чи дублікати тестових jobs.

## Локальна перевірка саме цієї зміни

| Перевірка | Фактичний результат |
|---|---|
| actionlint 1.7.7 для tests.yml | Пройдено без помилок |
| YAML parsing / структурне порівняння з HEAD | Відмінності лише send_telegram input та одна умова Telegram-job; tests job, defaults, push/PR triggers, permissions/environments/формати збережені |
| Таблиця умов Telegram | 36/36: manual on/off, push, PR, довірена/інша branch, owner/Dependabot; автоматична поведінка не змінена |
| Наявний Invoke-Tests.ps1, ValidateOnly | 8 локальних синтетичних preflight-комбінацій; без запуску тестів сайтів чи зовнішніх запитів |
| Основний проєкт net10.0 build --no-restore | Успішно, 0 errors / 0 warnings |
| Configuration Unit | 23 Passed / 0 Failed / 0 Skipped |
| Reporting tests із синтетичним TRX та HTTP-заглушками | 72 Passed / 0 Failed / 0 Skipped; включають success/failure, missing report/artifact, counts, escaping, delivery failure й прив’язку кнопок до run |
| Синтетичні success/failure TRX через workflow-report + Telegram dry-run | 2/2 сценарії: точні total/passed/failed, summary і дві безпечні TRX-копії у кожному; failure лишається FAILED, без реальних повідомлень чи вигаданих artifact URLs |
| git diff --check | Без помилок |

Локальні докази в ігнорованому results/manual-dispatch-verification: `checks.json`, `unit/configuration.trx`, `reporter/reporting.trx`. Це не live GitHub Actions результати. Нових залежностей не встановлювали; використано вже доступні actionlint, Ruby Psych, PowerShell та наявні .NET projects.

Не виконувалися: зміни даних сайтів, browser/live-тести, реальне надсилання Telegram, commit, push, GitHub workflow dispatch, зміна secrets/environments. Відомі Finmore/DemoQA product failures цією локальною зміною не виправлялися й не приховувалися.

## Що залишається перевірити наживо після окремої публікації

1. Появу нового checkbox у Run workflow й default true у GitHub UI.
2. Реальний manual Unit з true: runner, reports/artifacts і одне Telegram-повідомлення з URL саме цього run.
3. Другий manual Unit з false: ті самі тестові/reporting кроки без Telegram.
4. Реальний failure-run у дозволеному тестовому середовищі: артефакти й notification після failure, первинний test result не замаскований; delivery failure не стирає його.
5. Фактичні Environment approvals/branch restrictions і download permissions/retention у GitHub.

Виконати ці зовнішні дії можна лише окремо, з дозволом власника. Локальна перевірка не оголошується їх заміною. Для звичайного використання нового прапорця додаткова архітектура чи міграція CI не потрібні.
