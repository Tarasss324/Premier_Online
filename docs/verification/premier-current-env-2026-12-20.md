# Повторний Premier-прогін на чинному оточенні

Дата: 2026-12-20. Підстава: користувач прямо уточнив, що попередньо заблокований Premier-набір має працювати на тому самому оточенні, що й решта Premier-тестів.

Усі HomePageTests/HeaderTests/SignInTests/RegistrationTests вже використовують спільні UiTestBase і TestConfig. У .env/.env.prod та чинному workflow вибрано prod. Попередні 15 SetUp-падінь були наслідком примусового TEST_ENV=stage за попереднім рішенням, а не дефектами сторінок Premier чи окремої тестової бази.

## Фактичний результат

**14 Passed, 0 Failed.** Один окремий існуючий Explicit-кейс не вибраний до стандартного виконання; запису про нього у цьому TRX немає. Стандартний прогін тривав 25 секунд. Тести реально виконали UI-сценарії, включно з успішним входом. Жодних тестів, assertions, ProductionHosts, allowlist чи захисних умов у коді не змінено. Використано наявний підтримуваний режим prod з явним ALLOW_PRODUCTION_TESTS=true у процесі відповідно до уточнення користувача; production не перейменовувався на stage.

Невиконаний сценарій — RegistrationSucceedsWithValidData. Він раніше позначений Explicit: для повної реєстрації потрібне середовище з тестовими CAPTCHA-ключами; production не приймає автоматичну реєстрацію. Атрибут не доданий під час цього повторного запуску й не використаний для приховування нового падіння. CAPTCHA не обходилася, новий акаунт у цьому сценарії не створювався.

```sh
TEST_ENV=prod ALLOW_PRODUCTION_TESTS=true dotnet test TestProject.csproj --no-build --no-restore \
  --filter 'FullyQualifiedName~HomePageTests|FullyQualifiedName~HeaderTests|FullyQualifiedName~SignInTests|FullyQualifiedName~RegistrationTests' \
  --logger 'trx;LogFileName=premier-current-env.trx' \
  --results-directory results/verification-20261220/premier-current-env
```

[Фактичний TRX](../../results/verification-20261220/premier-current-env/premier-current-env.trx). І CLI, і TRX підтверджують рівно 14 виконаних і успішних прикладів; додаткового запису NotExecuted/Skipped у цьому TRX немає. П’ятнадцятий Explicit відомий із коду, але в цьому запуску не вибраний. Тому не заявляємо «15 Passed» чи зафіксований runner-ом Skipped.

Попередній [повний звіт](full-test-run-2026-12-20.md) зберігає історичні результати STAGE-спроби; цей документ її уточнює й замінює висновок про блокування 14 стандартних Premier-кейсів для поточної дозволеної конфігурації. Попередні Finmore/DemoQA product failures цим прогоном не перевірялися й не оголошуються виправленими. Підсумкові лічильники всього проєкту повторно не агрегувалися: цей запуск стосується лише Premier.

## Workflow

[Перевірка відповідності скілу](../architecture/workflow-skill-check.md): git diff workflow відносно HEAD порожній; новий скіл ще не реалізований у ньому. Це не підтвердження стану віддаленого GitHub Actions. Перевірено локально, без запуску workflow чи Telegram.
