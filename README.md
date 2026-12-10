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

Ці тести відкривають DemoQA напряму й не потребують `TEST_ENV`, `BASE_URL` або
облікових даних Premier Online. Для прогону лише Premier Online можна виключити DemoQA:

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test --filter 'TestCategory!=DemoQA'
```

`PracticeFormComponent` містить локатори, `PracticeFormPage` — відкриття та заповнення,
`PracticeFormData` — синтетичні дані, `PracticeFormTests` — 15 тестових випадків:
повне заповнення з картинкою та перевіркою всіх значень у модальному вікні,
мінімальне заповнення для трьох варіантів статі, пропуск кожного обов’язкового поля,
невалідні email і телефон, залежність міста від штату. Кліки й введення тексту
виконуються через універсальний `Clicker`. Для нативних списків календаря та
завантаження файлу використовуються спеціальні API Playwright. Allure отримує
скріншот успішного повного заповнення та скріншоти падінь.

Додатковий `ClosingSubmissionResultResetsForm` позначено `Explicit`: під час перевірки
DemoQA кнопка `Close` залишала модальне вікно відкритим через JavaScript-помилку
`TypeError: Lr.findDOMNode is not a function`. Це окремий тест для
відтворення дефекту, який можна запустити явно:

```sh
dotnet test --filter Name=ClosingSubmissionResultResetsForm
```

## Allure report

Перед першим запуском встановіть Allure CLI:

```sh
brew install allure
allure --version
```

Альтернативно через Node.js:

```sh
npm install -g allure
allure --version
```

Після запуску тестів Allure зберігає результати в `allure-results` у каталозі тестової
збірки (для Debug — `bin/Debug/net10.0/allure-results`):

```sh
dotnet test
allure serve bin/Debug/net10.0/allure-results
```

У звіті для `RegistrationTests` відображаються окремі кроки відкриття форми, заповнення,
відправлення та перевірки результату з їхніми статусами й тривалістю. PNG-скріншоти
повної сторінки додаються до відповідних кроків після відкриття форми, заповнення та
успішної перевірки результату. Повідомлення валідації й успіху спочатку очікуються на
сторінці, а потім знімаються. Якщо тест падає, базовий клас автоматично додає скріншот
стану сторінки до teardown; помилка його створення записується в NUnit і не підміняє
початкову помилку тесту. Для окремого
генерування звіту без автоматичного відкриття браузера використовуйте:

```sh
allure generate bin/Debug/net10.0/allure-results -o allure-report --clean
allure open allure-report
```

Після нового запуску тестів повторіть `allure generate`: вже згенерований каталог
`allure-report` автоматично не оновлюється. Щоб переглянути скріншот, відкрийте
`Suites` → `RegistrationTests` → потрібний тест → розгорніть крок у `Test body`
та натисніть назву PNG-вкладення. Якщо відкрито старий звіт через `allure serve`,
запустіть його знову з актуального каталогу результатів.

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
