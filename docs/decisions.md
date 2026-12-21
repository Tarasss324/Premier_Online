---
schema_version: 1
approval_status: Approved
verification_status: VALID
last_verified_commit: dd86d2caad00660c93e9c92bef6f550de460b359
last_verified_at: 2026-12-21
verification_scope: "Local working-tree review 2026-12-21; see docs/architecture/ai-infrastructure-review.md; not a verified HEAD or remote CI"
sources: [AGENTS.md, Config/sites.json, Config/run-profiles.json]
shared_dependencies: [TestProject.csproj, tools/ci/Test-RunPlan.psm1]
---
# Decision Memory

Статус рішення (Proposed/Approved/Superseded) незалежний від verification. Джерело нових погоджень — поточний діалог, CHECKPOINT A і відповіді користувача «1. так / 2. оптимізуй / 3. так, зафіксуй HTML/Telegram reporting».

| ID | Статус | Рішення, причина та обмеження |
|---|---|---|
| AI-DEC-001 | Approved | Зберегти C#/.NET 10, NUnit/VSTest, Playwright PageTest і API lifecycle; без Reqnroll/DI migration. Мінімальний scope, збереження працездатності. Замінює припущення вкладеного master prompt про BDD/hooks. |
| AI-DEC-002 | Approved | Оптимізувати наявні скіли, зберегти Designer і окреме погодження кейсів; не створювати новий скіл. Нормалізувати Analyzer/Reviewer paths. |
| AI-DEC-003 | Approved | Зберегти **HTML/Telegram reporting**: TRX/XML → поточні HTML/summary/Telegram, незмінний дизайн і кнопки. Gate JSON — окремий службовий результат. Попередню загальну заборону HTML у AGENTS замінено цим рішенням. |
| AI-DEC-004 | Approved | Реалізувати сім механізмів через AGENTS/Skills/Markdown/Git і один gate для macOS/Linux з reuse PowerShell runner. Поточні profile/browser/workers й захисти CI зберігаються. Погоджений мінімальний план CHECKPOINT A. |
| AI-DEC-005 | Approved | Functional Memory лишається у docs/analysis/<feature>/, не дублюється в requirements/test-design; додаються Project Map, Decision і Task Memory. |

| AI-DEC-006 | Superseded | Погоджено у поточному діалозі: ручний Unit дозволено з feature-гілок без site secrets і Telegram. Живі site-профілі та Telegram залишаються лише на default branch; Unit виконує спільний gate й reporter tests. |

| AI-DEC-007 | Approved | За прямим уточненням користувача ручний запуск із feature-гілок дозволено для всіх наявних профілів, а не лише Unit. Збережено credentials/connectivity preflight, профільні environment secrets та перевірки дозволених URL/операцій. GitHub Environment protections не змінюються; Telegram залишається default-branch-only. Замінює AI-DEC-006. |

| AI-DEC-008 | Approved | На прямий запит користувача Telegram job/notify step виконують always(), без branch/event/actor/send_telegram фільтрів. Формат не змінюється. Для захисту secrets репортер завантажується з default branch; PR-код не виконується в notification job. Змінює лише Telegram-частину AI-DEC-007. Недоступні secrets/runner/мережа залишаються фізичними обмеженнями доставки. |

Не переносити approval сценарію на операційний дозвіл. Зовнішні workflows/Telegram/production, нові бізнес-сценарії та дорогі benchmark-прогони цим впровадженням не дозволені. Фактичний remote CI потребує окремої перевірки.
