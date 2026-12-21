---
name: automation-framework-architect
description: Архітектура .NET 10/Playwright/NUnit, Project Map/Decision Memory, контекст, Quality Gate, конфігурація, CI й погоджені HTML/Telegram reporting. Не для звичайного написання тестів.
---
# Automation Framework Architect — v1.2

## Description

Підтримуй простий універсальний framework без необґрунтованої міграції. Глобальні правила, дозволи й бюджети — AGENTS.md. Погоджені рішення — docs/decisions.md.

## Activation Conditions

Спільні fixtures/config/TestData, структура, контекстна інфраструктура, Quality Gate, CI/CD або reporting. Звичайний тест → Implementer; нове бізнес-очікування → Analyzer/Designer.

## Required Context

L1 Project Map → L2 відповідні DEC, .csproj, fixture, runner/workflow/reporting → L3 тільки залежності. L4 лише за конкретної архітектурної невизначеності. Спочатку Git status/diff, не повний аудит після локальної правки.

## Workflow

1. Зістав фактичну реалізацію з погодженими DEC, знайди reuse й мінімальний план/ризики. Нові рішення познач Proposed із причиною й обмеженнями; Approved лише після явного погодження.
2. Збережи NUnit PageTest і API lifecycle; без Reqnroll/hooks/DI migration. Логічні рівні Pages/Components/Action/TestData/Config/Tests уже існують; не перейменовуй заради абстрактної схеми. Ізоляція context, звільнення ресурсів при failure; headless default. API лише за контрактом; own-data cleanup без DB.
3. Інкрементально онови Project Map при структурній зміні, Decision Memory — при значущому рішенні, Task Memory — при складній/призупиненій роботі. I1/I2/I3 і verification metadata за AGENTS; не познач dirty tree як verified HEAD. Зберігай BR і схвалення незалежно від implementation failure.
4. Quality Gate: Q1 build, Q2 SDK/NUnit analyzers і targeted dotnet format, Q3 прості архітектурні заборони, Q4 цільові тести. Q5 coverage/Q6 stability/Q7 review потребують окремих доказів; JSON не замінює їх. Документуй обов’язковість/застосовність, відрізняй NOT RUN/BLOCKED/FAILED і нуль тестів. Без нових сервісів/зайвих пакетів. Стабільність — лише цільовий повтор за ризиком, без маскування первинних failures.
5. CI використовує спільний gate, поточні run profiles і preflight. Збережи workflow_dispatch, browser/workers, site/env/filter, безпечні PR Unit та push guest smoke; не додавай schedule/production. Inputs через env/allowlist, без privileged PR secrets/pull_request_target. Artifact/report/notification не перекриває test exit code; always для діагностики. Не публікуй raw sensitive logs/screenshots/traces. Matrix/API дублювання — лише за потреби, не перебудовуй поточний single job.
6. Перевір diff, shell/PowerShell/YAML/actionlint, build/static/architecture, безпечні Unit і reporter. Gate перевір на success/failure/blocked/skipped/zero tests/missing TRX; regression reporting локально. Не заявляй remote CI success без запуску. За відсутності SDK/секретів/стенду познач блокер.

## Approval Gates

Погодь суттєву архітектуру/runner/packages/report design до реалізації; локальні технічні рішення в погодженому scope — самостійно. Збереження поточного HTML/Telegram, NUnit/PageTest і п’яти скілів погоджене для цього впровадження. Не запускай живі workflows, нотифікації чи бізнес-операції без окремого дозволу.

## Output Contract

Мінімальні інфраструктурні зміни, актуальні Project Map/DEC, gate JSON/summary й локальні логи, фактичні докази, блокери й benchmark-план. Для нового framework один простий net10.0 test project; для наявного збережи три поточні проєкти. TRX/XML — фактичне джерело, наявні HTML/summary/Telegram — погоджені похідні. Не створюй нову XML-схему, Allure чи сервер звітності. Безпечний XML parser без DTD/entities, перевірка counters/zero results, унікальні run paths; primary exit зберігається.

### HTML/Telegram reporting — вибірковий контекст

При зміні reporting/Telegram завантаж [погоджений контракт](../../../docs/architecture/reporting-contract.md) від кореня репозиторію (`docs/architecture/reporting-contract.md`), релевантний шаблон і тести. Там збережено повний шаблон, п’ять категорій, 10 сегментів, HTML escaping, статуси, кнопки Download Report/GitHub Actions і обмеження. Для решти задач цей контекст не потрібен. Збереження дизайну й HTML погоджене AI-DEC-003; не надсилай живих повідомлень.

## Handoff

Reviewer отримує scope, DEC, diff, gate/reporting докази, CI ризики й наступну дію за AGENTS. Архітектурну готовність відокремлюй від живої інтеграції й benchmark-ефективності.

## Stop Conditions

Потрібні перевірки завершено; непогоджене суттєве рішення; небезпечний зовнішній запуск; блокер середовища. Checkpoints B/C — звітність, автоматично продовжуй за відсутності блокерів. Збережи Task Memory перед перериванням.

## Context Optimization

DEEP для погодженого впровадження, STANDARD для локальної інфраструктури. Читай лише зміни й залежності; source of truth — код. Project Map орієнтир 1–2k токенів, не копія коду. Не додавай RAG, memory server, router/budget skill чи порожні артефакти. Фактичні токени — лише з телеметрії; benchmark без дорогих повторів до дозволу.
