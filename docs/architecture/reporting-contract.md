---
schema_version: 1
approval_status: Approved
verification_status: VALID
last_verified_commit: dd86d2caad00660c93e9c92bef6f550de460b359
last_verified_at: 2026-12-21
verification_scope: "Local working-tree review 2026-12-21; see docs/architecture/ai-infrastructure-review.md; not a verified HEAD or remote CI"
sources: [.agents/skills/automation-framework-architect/SKILL.md, tools/TestReporting/WorkflowTelegramFormat.cs, tools/TestReporting/WorkflowReport.cs, tools/TestReporting/report.html]
shared_dependencies: [tools/TestReporting/RunNotification.cs, tools/TestReporting/ReportLinks.cs]
---
# Погоджений HTML/Telegram reporting

Після кожного workflow, незалежно від гілки, event, actor і результату, Telegram job та notify step мають always(); перемикача send_telegram немає (AI-DEC-008). Надсилай одне повідомлення, якщо runner, репортер, мережа й секрети доступні. Reporter checkout — default branch, без виконання PR-коду із secrets. Telegram Bot API sendMessage, GitHub Secrets TELEGRAM_BOT_TOKEN, TELEGRAM_CHAT_ID (або наявні назви). Не показуй секрети, повні логи чи конфіденційні дані.

Збережи погоджений користувачем формат Premier Online Tests: та сама послідовність блоків, англомовні назви, emoji, жирні заголовки, числові показники, 10-сегментний індикатор, роздільники й дві окремі URL-кнопки. Не замінюй його спрощеним шаблоном. Назва та значення динамічні для кожного проєкту/запуску.

```text
🎭 {PROJECT_NAME}   {STATUS_EMOJI} {STATUS}
{ACTUAL_TEST_TYPES} · Build #{RUN_NUMBER}

📅 {DD.MM.YYYY} · {HH:mm}

──────────────────────

🎯 {SUCCESS_RATE}% SUCCESS RATE

{PROGRESS_BAR_10_SEGMENTS}

🧪 {TOTAL} Total tests

🟢 {PASSED} Passed · {PASSED_PCT}%
🔴 {FAILED} Failed · {FAILED_PCT}%
🔵 {SKIPPED} Skipped · {SKIPPED_PCT}%
🟠 {BROKEN} Broken · {BROKEN_PCT}%
⬜ {NOT_EXECUTED} Not Executed · {NOT_EXECUTED_PCT}%

──────────────────────

⚙️ Run Information

🌿 Branch — {BRANCH}
🌐 Browser — {BROWSER}
💻 Environment — {RUNNER_OS} ({TARGET_ENV_IF_KNOWN})
⏱ Duration — {DURATION}

──────────────────────
```

Рендер: HTML parse_mode з escape динамічного тексту; жирні значення заголовка, статусу, success rate, total і лічильників; branch/browser — code. Дата/час за погодженим timezone (за замовчуванням Europe/Kyiv). ACTUAL_TEST_TYPES — реально запущені типи, напр. UI · API · E2E; Unit тільки якщо такі тести є. Не підставляй статичні значення з прикладу.

Статус: 🟢 SUCCESS — усі тести passed і виконання успішне; 🟡 WARNING — немає failure, але є skipped/not executed або неповні дані; 🔴 FAILED — є failure/broken чи помилка build/test; ⚪ CANCELLED — скасовано. Не приховуй помилки звітності. Лічильники п'яти категорій взаємовиключні, підтверджені TRX/метаданими runner; Broken — підтверджена технічна помилка тесту, Not Executed — підтверджений незапущений тест, Skipped — підтверджений пропуск. Якщо джерело не розрізняє категорії, не вигадуй розподіл: познач невідоме «—» та поясни обмеження. Total включає всі підтверджені результати, success rate = Passed / Total × 100, частки з точністю до одного десяткового знака без зайвого .0; 0/невідомий total — rate недоступний. Індикатор 10 emoji-сегментів пропорційно підтвердженим результатам (🟩🟥🟦🟧⬜), округлення до 10; точні відсотки лишаються у списку. Контрольний приклад: 72 Passed, 1 Not Executed із 73 = 98.6% та WARNING, 10 зелених сегментів при округленні.

За наявності failed/broken додай короткий блок Failed Tests з ID без повних логів перед останнім роздільником; якщо немає — не додавай. Скорочуй список при ліміті повідомлення, а не основні блоки.

Використовуй reply_markup.inline_keyboard: дві кнопки в окремих рядках, саме «📥 Download Report» (дійсний artifact-url поточного HTML-звіту; TRX лишається джерелом) та «🔗 GitHub Actions» (дійсний run URL). Не замінюй кнопки текстовими лінками. Якщо звіт/артефакт не створено, явно повідом «Report unavailable», залиш лише дійсну GitHub Actions кнопку; не створюй фальшиве посилання. Авторизація GitHub та строк зберігання залишаються обов'язковими обмеженнями.

Без секретів (напр. fork PR) явно познач пропущене сповіщення. Безпечне JSON-кодування, timeout/retry; помилка Telegram не підміняє статус тестів. Не надсилай тестове повідомлення чи запускай живий workflow без явного дозволу. Не змінюй погоджений дизайн без згоди.



TRX/XML є фактичним джерелом. Поточні tools/TestReporting/{WorkflowReport,WebReport,WorkflowTelegramFormat,TelegramMessage,RunNotification,ReportLinks}.cs і report.html реалізують погоджені похідні. HTML не замінюється й не видаляється; gate JSON — окремий службовий результат. Цей контракт перенесено зі скіла Architect для вибіркового завантаження, не змінено формат.
