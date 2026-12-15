# Premier Online UI tests

Потрібні .NET SDK 10 та Chromium для Playwright.

```sh
dotnet restore
dotnet build
pwsh bin/Debug/net10.0/playwright.ps1 install chromium
```

Якщо PowerShell не встановлений, браузер можна встановити драйвером, який постачається з Playwright:

```sh
bin/Debug/net10.0/.playwright/node/darwin-arm64/node bin/Debug/net10.0/.playwright/package/cli.js install chromium
```

Запуск на prod:

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test
```

Щоб запустити лише UI-тести Premier Online, без WordPress API та DemoQA:

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test \
  --filter 'FullyQualifiedName~HomePageTests|FullyQualifiedName~HeaderTests|FullyQualifiedName~SignInTests|FullyQualifiedName~RegistrationTests'
```

Локатори шапки й форм використовують поточні ролі елементів та атрибути `name`.
Ratings відкриває `/event-ratings`, а Help — чат підтримки; тест чекає відкриття
віджета Freshchat. Після успішного входу також допускається вікно
`Event Email Address Required`, якщо тестовий акаунт потребує доповнення профілю.

Сценарій `RegistrationSucceedsWithValidData` має атрибут `Explicit`: prod відхиляє автоматичну реєстрацію через reCAPTCHA. Перевірки заповнення форми та різних паролів запускаються у звичайному прогоні. Для повної реєстрації потрібне середовище з тестовими ключами reCAPTCHA; після його налаштування цей сценарій можна запустити окремо через `--filter Name=RegistrationSucceedsWithValidData`.

Адреса та облікові дані беруться з `.env.prod` у корені проєкту:

```dotenv
BASE_URL=https://www.premieronline.com
TEST_USER_EMAIL=your-test-account@example.com
TEST_USER_PASSWORD=your-test-password
```

Змінні процесу мають пріоритет над `.env.prod`. Без облікових даних пропускається лише тест успішного входу; також підтримується `testcredentials.json` з полями `email` та `password`. Обидва файли з секретами ігноруються Git.

Для stage вкажіть його окремий хост у `Config/environments.json`, URL у `.env.stage` та запустіть `TEST_ENV=stage dotnet test`. Для local підтримуються localhost, 127.0.0.1 та ::1. Prod URL не можна використовувати під назвою stage або local.

## WordPress API tests

API-тести для `https://dev.emeli.in.ua/wp-json/wp/v2/` читають облікові дані
зі змінних процесу або з `.env` у корені проєкту:

```dotenv
WP_USER=your-wordpress-username
WP_APP_PASSWORD="your-wordpress-application-password"
```

Потрібен Application Password, створений у профілі WordPress. Змінні процесу
мають пріоритет над `.env`. Якщо логін або пароль відсутні чи порожні,
тести завершуються помилкою конфігурації до створення API-контекстів.
Для API-тестів не потрібні `TEST_ENV`, `BASE_URL` та облікові дані Premier Online.

```sh
dotnet test --filter 'FullyQualifiedName~CrudTests|FullyQualifiedName~ValidationTests|FullyQualifiedName~PerformanceTests'
```

## DemoQA Practice Form

Окремий набір тестів для https://demoqa.com/automation-practice-form:

```sh
dotnet test --filter TestCategory=DemoQA
```

Ці тести відкривають DemoQA напряму. Команда вище запускає їх без налаштування
середовища Premier Online.

`PracticeFormComponent` містить локатори, `PracticeFormPage` — відкриття та заповнення,
`PracticeFormData` — синтетичні дані, `PracticeFormTests` — 15 тестових випадків:
повне заповнення з картинкою та перевіркою всіх значень у модальному вікні,
мінімальне заповнення для трьох варіантів статі, пропуск кожного обов’язкового поля,
невалідні email і телефон, залежність міста від штату. Кліки й введення тексту
виконуються через `Clicker`. Для нативних списків календаря та завантаження
файлу використовуються API Playwright.

Додатковий `ClosingSubmissionResultResetsForm` позначено `Explicit`: під час перевірки
DemoQA кнопка `Close` залишала модальне вікно відкритим через JavaScript-помилку
`TypeError: Lr.findDOMNode is not a function`. Це окремий тест для
відтворення дефекту, який можна запустити явно:

```sh
dotnet test --filter Name=ClosingSubmissionResultResetsForm
```

## Конфігураційні тести

Перевірка конфігурації без браузера та мережі:

```sh
dotnet test --filter TestCategory=Unit
```

Структура:

- `Components/` — локатори, перевірки готовності й дії шапки та форм.
- `Pages/` — відкриття сторінок і компонування компонентів.
- `Tests/` — сценарії та перевірки результатів.
- `Config/` — завантаження `.env` та перевірка середовища.
- `TestData/` — тестові дані й завантаження облікових даних.

## HTML-звіт автотестів

Для локальної генерації звіту достатньо .NET SDK 10. Запустіть конфігураційні тести з TRX-репортером, а потім виконайте команду генерації. Вона працює й після невдалого прогону.

```sh
dotnet test --filter TestCategory=Unit --logger 'trx;LogFileName=unit.trx' --results-directory results/unit
dotnet run --project tools/TestReporting/TestReporting.csproj -- generate --groups unit
```

Відкрийте `test-report/index.html` у браузері. Пошук, фільтр статусів і поділ на сторінки працюють із локального файла. Параметр URL `?status=failures` відкриває результати з фільтром неуспішних і перерваних тестів. Для інших груп використовуйте команди з workflow та передайте потрібні групи через `--groups premier demoqa api unit`. За замовчуванням репортер очікує `results/<група>/<група>.trx` для всіх чотирьох груп. Параметри `--results` та `--output` задають інші каталоги. Репортер записує HTML, Markdown і `telegram-summary.json` також для неповних прогонів. Для неповних прогонів і запусків із нулем тестів команда повертає код 1.

```sh
dotnet test tools/TestReporting.Tests/TestReporting.Tests.csproj
```

### GitHub Actions і Telegram

`Автотести` у [tests.yml](.github/workflows/tests.yml) запускає наявні NUnit-команди послідовно. Консольний проєкт [TestReporting](tools/TestReporting/TestReporting.csproj) використовує стандартну бібліотеку .NET. Команда `generate` читає TRX, готує зведення для Actions і Telegram та формує HTML із вбудованого [шаблону](tools/TestReporting/report.html). Артефакт `test-web-report-<номер-спроби>` містить автономний `index.html`, а `test-results-<номер-спроби>` — зведення і базу порівняння, коли доступні всі результати. GitHub зберігає артефакти до 14 днів у межах політики репозиторію. Завантаження може вимагати входу в GitHub. [Документація про артефакти GitHub Actions](https://docs.github.com/en/actions/concepts/workflows-and-actions/workflow-artifacts).

Під час невдалого тесту наступні групи й формування звіту продовжуються. Збій команди, неповні результати або помилка формування чи завантаження звіту залишають тестове завдання червоним. Якщо публікацію не ввімкнено, завдання Pages пропускається. Коли її ввімкнено, збій завантаження або перевірки URL завершує окреме завдання помилкою, навіть якщо тести успішні. Збій доставки Telegram також позначається окремо.

Команда `telegram` читає `telegram-summary.json` після завершення завдання публікації та формує повідомлення в режимі HTML. Дату показує за `Europe/Kyiv`, а тривалість визначає за мітками TRX. Браузер береться з `PLAYWRIGHT_BROWSER`, яку workflow встановлює для Playwright. Кнопка **Full Report** з’являється після підтвердження вебпублікації. **Failures** відкриває фільтрований звіт за наявності неуспішних або перерваних тестів. Коли доступний лише артефакт, повідомлення містить кнопку **Download Report**. [Формат повідомлень і кнопок Telegram Bot API](https://core.telegram.org/bots/api#sendmessage), [налаштування браузера Playwright .NET](https://playwright.dev/dotnet/docs/browsers#run-tests-on-different-browsers).

У **Settings → Secrets and variables → Actions** для доставки потрібні `TELEGRAM_BOT_TOKEN` та `TELEGRAM_CHAT_ID`. `TEST_USER_EMAIL`, `TEST_USER_PASSWORD`, `WP_USER` та `WP_APP_PASSWORD` передаються відповідним тестовим крокам. Публікація Pages має окремі налаштування в розділі нижче. Генерація звіту та попередній перегляд працюють без секретів Telegram.

Репортер зберігає в тому самому `baseline.json` відсоток успішності, кількість Passed і Failed, браузер та доступну тривалість. Для динаміки використовує попередній завершений запуск того самого workflow, події, гілки, набору тестів і браузера. Артефакти старого формату підходять для Markdown-порівняння відсотка, а для динаміки Telegram потрібен попередній артефакт із новими лічильниками. Якщо такого запуску немає, секція динаміки прихована.

У легенді Telegram `NotExecuted` з TRX відображається як **Not Executed**. HTML і Markdown включають ці сценарії до кількості пропущених. Аварійні результати TRX, зокрема `Error`, `Timeout` та `Aborted`, потрапляють до **Broken**. Якщо NUnit записав рядок як `Failed`, його помилка залишається у **Failed Tests** навіть за типу `TimeoutException`. Повідомлення про неповний прогін або некоректні лічильники показує стан запуску без загальної статистики.

#### Попередній перегляд Telegram

Після команди `generate` виконайте:

```sh
dotnet run --project tools/TestReporting/TestReporting.csproj -- telegram --dry-run
```

Команда виводить JSON із HTML-полем `text` та рядами кнопок у `reply_markup.inline_keyboard`, якщо для них доступні URL. Вона не звертається до Telegram. Для іншого каталогу звіту задайте `TELEGRAM_SUMMARY_PATH` зі шляхом до його `telegram-summary.json`.

Після скасування workflow завдання публікації та доставки не стартують. PR із форків пропускають workflow jobs, а запуски від Dependabot пропускають публікацію і Telegram. Під час повторного запуску тести створюють окремі артефакти за номером спроби. Якщо повторено лише публікацію або Telegram, вони використовують ID артефакту і номер спроби того завдання, яке виконувало тести. Повторна спроба доставки через інтерфейс GitHub може надіслати нове повідомлення. [Правила повторних запусків GitHub Actions](https://docs.github.com/en/actions/how-tos/manage-workflow-runs/re-run-workflows-and-jobs).

### Увімкнення публічної вебсторінки

Увімкніть Pages лише після погодження публічного доступу до зведених результатів. Поточний проєкт розміщений в особистому репозиторії. Якщо звіти мають бути доступні тільки визначеним користувачам, залиште публікацію вимкненою. Для закритого варіанта потрібен окремий хостинг з автентифікацією або приватний Pages-сайт у репозиторії організації GitHub Enterprise Cloud та інтеграція для перевірки доступу. [Керування видимістю GitHub Pages](https://docs.github.com/en/enterprise-cloud@latest/pages/getting-started-with-github-pages/changing-the-visibility-of-your-github-pages-site).

1. У погодженому окремому репозиторії для звітів створіть гілку `gh-pages` із файлом `.nojekyll` у корені. У **Settings → Pages** виберіть **Deploy from a branch → gh-pages → /(root)** і дочекайтеся HTTPS-адреси сайту. Окремий репозиторій дозволяє додавати звіти без змін наявного сайту та без запуску автотестів від кожної публікації. [Налаштування джерела публікації](https://docs.github.com/en/pages/getting-started-with-github-pages/configuring-a-publishing-source-for-your-github-pages-site).
2. Створіть fine-grained PAT із доступом лише до репозиторію звітів. Потрібні **Contents: Read and write** та **Pages: Read-only**. Акаунт токена має мати право запису в гілку публікації й підтверджену адресу електронної пошти. Збережіть токен як secret `TEST_REPORTS_PAGES_TOKEN` у **Settings → Environments → test-report-publication** в репозиторії автотестів. Надавайте доступ до цього environment лише довіреним гілкам. Вбудований `GITHUB_TOKEN` використовується для читання коду й історії артефактів. [API для збереження файлів](https://docs.github.com/en/rest/repos/contents#create-or-update-file-contents), [API GitHub Pages](https://docs.github.com/en/rest/pages/pages#get-a-github-pages-site).
3. У **Settings → Secrets and variables → Actions → Variables** додайте `TEST_REPORTS_REPOSITORY` зі значенням у форматі `власник/репозиторій`. Для активації встановіть репозиторну змінну `PUBLISH_TEST_REPORTS` у `true`. Публікація виконується для запусків цього репозиторію, дозволених правилами environment.

Команда `publish` отримує адресу з API Pages і додає `runs/<ID-репозиторію>/<ID-запуску>/<номер-спроби>/index.html` у гілку. Кожна спроба має власний URL. Повторна публікація перевіряє ідентичність уже записаного файла, а паралельні публікації повторюють запит у разі конфлікту. Публікатор передає URL далі лише після отримання тієї самої HTML-сторінки за HTTPS без автентифікації. Перевірка очікує розгортання до 10 хвилин. Окремий HTML може мати розмір до 1 МБ. Опубліковані звіти зберігаються до видалення адміністратором із джерела Pages. Автоматичного очищення немає, а Git зберігає історію. Стежте за квотами Pages під час тривалого використання. [Ліміти GitHub Pages](https://docs.github.com/en/pages/getting-started-with-github-pages/github-pages-limits).

### Перевірка на GitHub

1. Залиште `PUBLISH_TEST_REPORTS` вимкненим і запустіть **Actions → Автотести → Run workflow**. Перевірте Markdown у **Summary**, розпакуйте HTML-артефакт і відкрийте `index.html`. У Telegram перевірте кнопки **Download Report** і **GitHub Actions**.
2. Після погодження й налаштування Pages повторіть запуск. Дочекайтеся зеленого завдання публікації, відкрийте URL із Telegram у приватному вікні браузера і звірте гілку, SHA та підрахунки з Actions. **Re-run all jobs** має створити інший URL, а попередня адреса має залишитися доступною.
3. Для контрольованої перевірки використовуйте довірену гілку, дозволену в environment. Для зеленого сценарію запустіть workflow із тестовою конфігурацією лише для наявних груп, узгодивши список `--groups` із командами. Для червоного сценарію тимчасово додайте в цій гілці unit-тест із невдалою перевіркою. Перевірте, що тестове завдання червоне, HTML показує невдалий тест, а Telegram отримує посилання після публікації.
4. Щоб перевірити помилку публікації, використайте окреме тестове налаштування з увімкненим `PUBLISH_TEST_REPORTS` і видаліть токен або вкажіть некоректну ціль. Очікуються червоне завдання публікації та Telegram із резервним посиланням.

У CI звіт використовує назви методів і класів із коду, приховує аргументи параметризованих тестів і показує категорії помилок. Сирі TRX, stack traces, stdout і вкладення не завантажуються до артефактів та Pages. У наявних тестах немає налаштованого збору скриншотів, відео чи trace. Локальний звіт показує короткий текст помилки, маскуючи відомі значення зі змінних процесу, URL, електронні адреси та поширені поля з обліковими даними. Маскування не розпізнає довільні персональні дані. Переглядайте локальний HTML перед поширенням. Метадані вебзвіту, зокрема назва гілки, імена тестів і час запуску, будуть видимі відвідувачам публічного Pages-сайту.
