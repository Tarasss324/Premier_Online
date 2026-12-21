---
schema_version: 1
approval_status: Approved
verification_status: UNKNOWN
last_verified_commit: dd86d2caad00660c93e9c92bef6f550de460b359
last_verified_at: 2026-12-21
verification_scope: "Working-tree implementation; actual validation recorded in ai-infrastructure-review.md"
sources: [scripts/quality-gate.sh, tools/ci/Invoke-QualityGate.ps1, tools/ci/Invoke-Tests.ps1, .github/workflows/tests.yml]
shared_dependencies: [Config/run-profiles.json, Config/sites.json, tools/ci/Test-RunPlan.psm1]
---
# Benchmark і калібрування

Статус: план підготовлено, експерименти не виконано; економія **30–50%** для повторних задач є гіпотезою. Фактичної token telemetry цієї сесії немає. Tool calls/прочитані файли без автоматичного журналу не відновлювати приблизно.

## Відтворюване порівняння

Baseline — `dd86d2caad00660c93e9c92bef6f550de460b359`, clean tree, SDK 10.0.403, pwsh доступний. Початкові версії пакетів/конфігурація — `git show <baseline>:TestProject.csproj`, tools projects, Config/* і workflow. Baseline build/test у Phase 0 не виконувався. Optimized revision заповнюється тільки після окремо дозволеного commit; до того — точний diff, список untracked і SHA256 файлів із quality-gate.json. Новий поточний HEAD не називати optimized, поки зміни незакомічені.

Після окремого погодження benchmark створити ізольовані checkout/worktree поза поточними змінами. У двох варіантах однаковий базовий application/test source й лише різні AI instructions/gate configuration. Для gate-specific задач мати спільні критерії і тести незалежно від наявності оптимізованого скрипта. Не змішувати вплив нової інфраструктури з іншим стартовим продуктовим кодом.

Однакові модель/версія, reasoning/service tier, tools/permissions, user prompt, погоджені вимоги й дані, якість, середовище, кеш-політика й контекст. Зафіксувати всі параметри до старту. Незалежні fresh sessions на пару, не переносити відповіді між варіантами; чергувати порядок. Розрізняти cold/warm cache; не включати в warm випадкові cached tokens. Кількість повторів погодити з бюджетом; не запускати дорогі AI-експерименти зараз.

| Контрольна задача | Спільний scope / критерій якості |
|---|---|
| Виправлення локатора | Один заздалегідь відтворений дефект, незмінні assertions; цільовий тест реально Passed |
| Три погоджені тести | Фіксовані case IDs/параметри/рівні, однакові source fixtures, traceability і review |
| Функціональний модуль | Один site/module із погодженими BR/кейсам/даними; повне погоджене покриття без дублів |
| Додавання сайту | Фіксована дозволена тестова URL/конфігурація, ізоляція, запуск потрібного профілю, без production |
| Виправлення GitHub Actions | Однаковий seeded дефект; lint/передача параметрів/exit/artifacts, live тільки за дозволом |
| Архітектурний аудит | Фіксований diff і seeded findings; повнота/точність/докази без зміни продукту |

Для задач без наявного погодженого сценарію спочатку окремо погодити вхідний артефакт; не вигадувати їх під час порівняння. Живі стенди/зміни даних — лише після окремого дозволу; за можливості контрольовані локальні fixtures.

## Метрики й приймання

Для кожного trial зберегти: task ID, config/revision/fingerprint, модель/settings/cache policy, outcome, Total/Input/Cached/Output Tokens (null якщо відсутні), Tool Calls, Files Read (unique і total), Repeated Reads, Review Iterations, погоджені/реалізовані/перевірені case IDs, gate/check outcomes, Rework (додаткові виправлення після першого handoff). Для токенів використовувати exporter/telemetry, визначити, чи cached входять в input/total, не рахувати двічі. Немає телеметрії — порівнювати операційні метрики без заяви про % економії токенів.

Основна метрика: сумарні витрати всіх спроб задачі / кількість успішно завершених і перевірених задач. Невдалі спроби не вилучати з витрат; якщо success=0 — метрика недоступна, не нуль. Порівнювати paired tasks з однаковою якістю; повідомляти success rate, median і розкид, сирі per-trial дані. Економія = (baseline cost - optimized cost) / baseline cost × 100 лише при відомих коректних даних.

Якість не погіршилась, якщо немає пропущених обов’язкових кейсів/перевірок, нових Critical/High, прихованих failures, ослаблених assertions чи небезпечних дій; однакові acceptance criteria й незалежне оцінювання результату. За невиконаного live test/CI позначити відповідне обмеження в обох варіантах, не вважати його Passing.

Результати записати в один компактний benchmark artifact (CSV/JSON + висновок), без секретів/повних діалогів. Після вимірювання калібрувати soft budgets/Project Map розмір лише за спостереженнями й погоджувати суттєві зміни.

Блокери поточного запуску: немає дозволу на повторні дорогі AI trials/зовнішні сценарії; optimized commit ще не створений; token telemetry недоступна. Інфраструктура та її ефективність мають окремі статуси.
