using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Serialization;

namespace TestReporting;

internal sealed record TelegramButton(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("url")] string Url);

internal sealed record TelegramKeyboard([property: JsonPropertyName("inline_keyboard")] TelegramButton[][] Rows)
{
    public static TelegramKeyboard? From(Func<string, string?> env, bool hasFailures)
    {
        var rows = new List<TelegramButton[]>();
        if (env("PUBLICATION_RESULT") == "success" && ReportLinks.Https(env("WEB_REPORT_URL")) is { } report)
        {
            rows.Add(hasFailures
                ? [new("📊 Full Report", report), new("🔍 Failures", report + "?status=failures#results-title")]
                : [new("📊 Full Report", report)]);
        }
        else if (ReportLinks.Https(env("WEB_ARTIFACT_URL")) is { } artifact)
            rows.Add([new("📥 Download Report", artifact)]);
        if (ReportLinks.Actions(env) is { } run)
            rows.Add([new("🔗 GitHub Actions", run)]);
        return rows.Count == 0 ? null : new(rows.ToArray());
    }
}

internal sealed record TelegramMessage(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("reply_markup"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TelegramKeyboard? Keyboard)
{
    [JsonPropertyName("parse_mode")]
    public string ParseMode => "HTML";
}

internal static class TelegramFormat
{
    private const int CharacterLimit = 4096;
    private const string Divider = "━━━━━━━━━━━━━━━━";
    private static readonly CultureInfo NumberFormat = CultureInfo.InvariantCulture;

    public static TelegramMessage Build(RunNotification? run, Func<string, string?> env)
    {
        if (env("REPORT_PROFILE") == "trx") return WorkflowTelegramFormat.Build(run, env);
        var stats = run?.Statistics;
        var valid = stats is { IsValid: true };
        var complete = valid && run!.Incomplete == false;
        var hasFailures = valid && (stats!.Failed > 0 || stats.Broken > 0);
        var keyboard = TelegramKeyboard.From(env, hasFailures);
        var divider = keyboard is not null ? $"\n\n{Divider}" : "";
        var text = Render(run, env, valid, complete, 100, 5) + divider;
        // Re-render shorter text fields instead of cutting rendered HTML or entities.
        if (text.Length > CharacterLimit)
            text = Render(run, env, valid, complete, 30, 5) + divider;
        for (var limit = 4; text.Length > CharacterLimit && limit >= 0; limit--)
            text = Render(run, env, valid, complete, 30, limit) + divider;
        return new(text, keyboard);
    }

    public static string ProgressBar(RunStatistics stats)
    {
        if (!stats.IsValid || stats.Total == 0)
            return "";

        int[] counts = [stats.Passed, stats.Failed, stats.Skipped, stats.Broken, stats.NotExecuted, stats.Other];
        string[] symbols = ["🟩", "🟥", "🟦", "🟧", "⬜", "🟨"];
        var blocks = counts.Select(count => (int)(count * 10L / stats.Total)).ToArray();
        var leftovers = Enumerable.Range(0, counts.Length).OrderByDescending(index => counts[index] * 10L % stats.Total);
        foreach (var index in leftovers.Take(10 - blocks.Sum()))
            blocks[index]++;
        if (blocks[0] == 10 && (stats.Failed > 0 || stats.Broken > 0))
        {
            blocks[0]--;
            blocks[stats.Failed >= stats.Broken ? 1 : 3]++;
        }
        return string.Concat(symbols.Select((symbol, i) => string.Concat(Enumerable.Repeat(symbol, blocks[i]))));
    }

    private static string Render(RunNotification? run, Func<string, string?> env, bool valid, bool complete, int nameLength, int listLimit)
    {
        var stats = valid ? run!.Statistics : null;
        var status = stats switch
        {
            { Failed: > 0 } => "🔴 FAILED",
            { Broken: > 0 } => "🟠 BROKEN",
            _ when !complete => "🟠 BROKEN",
            { Total: 0 } => "⚪ NO TESTS",
            { Skipped: > 0 } or { NotExecuted: > 0 } or { Other: > 0 } => "🟡 WARNING",
            _ => "🟢 PASSED"
        };
        var repository = env("GITHUB_REPOSITORY")?.Split('/').LastOrDefault();
        var project = (string.IsNullOrWhiteSpace(repository) ? "Premier Online" : repository)
            .Replace('_', ' ').Replace('-', ' ').ToUpperInvariant();
        var number = env("GITHUB_RUN_NUMBER") ?? "";
        var build = ReportLinks.IsId(number) ? $" · Build {Code("#" + number, 24)}" : "";
        var heading = $"🎭 {Bold(project, 42)}　<b>{status}</b>\n{SuiteLabel(run?.Groups)}{build}";
        var started = run?.Start ?? RunNotification.Timestamp(env("TEST_RUN_STARTED_AT"));
        if (started is { } timestamp)
        {
            var zone = TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Kyiv", out var kyiv)
                ? kyiv : TimeZoneInfo.FindSystemTimeZoneById("Europe/Kiev");
            heading += "\n\n📅 " + TimeZoneInfo.ConvertTime(timestamp, zone).ToString("dd.MM.yyyy · HH:mm", NumberFormat);
        }

        var sections = new List<string> { heading };
        if (!complete)
            sections.Add("⚠️ <b>Проблема запуску</b>\nДостовірне зведення за всіма наборами недоступне.");
        else if (stats!.Total == 0)
            sections.Add("🧪 <b>0</b> Total tests\nУ цьому запуску не виконано жодного тесту.");
        else
        {
            var history = run!.Previous;
            var rateDelta = RoundedRateDelta(stats, history);
            var trend = rateDelta.HasValue ? $"　{Trend(rateDelta.Value)} {Signed(rateDelta.Value)} в.п." : "";
            var perfect = stats.Total == stats.Passed;
            var legend = new List<string>
            {
                $"🟢 {Legend(stats.Passed, stats.Total, "Passed")}",
                $"🔴 {Legend(stats.Failed, stats.Total, "Failed")}",
                $"🔵 {Legend(stats.Skipped, stats.Total, "Skipped")}",
                $"🟠 {Legend(stats.Broken, stats.Total, "Broken")}"
            };
            if (stats.NotExecuted > 0)
                legend.Add($"⬜ {Legend(stats.NotExecuted, stats.Total, "Not Executed")}");
            if (stats.Other > 0)
                legend.Add($"🟡 {Legend(stats.Other, stats.Total, "Other")}");
            sections.Add($"{(perfect ? "🏆" : "🎯")} <b>{Percent(stats.PassRate)} SUCCESS RATE</b>{trend}\n\n" +
                         $"{ProgressBar(stats)}\n\n🧪 <b>{stats.Total}</b> Total tests\n\n" + string.Join('\n', legend));
            if (history is not null && rateDelta.HasValue)
                sections.Add(Dynamics(stats, run.Duration, history, rateDelta.Value));
        }

        if (stats is { Failed: > 0 })
            sections.Add(Problems("🚨", "Failed Tests", stats.Failed, run!.Failures, "невдалих тестів", nameLength, listLimit));
        if (stats is { Broken: > 0 })
            sections.Add(Problems("🛠", "Broken Tests", stats.Broken, run!.Broken, "перерваних тестів", nameLength, listLimit));

        var information = new List<string>();
        if (ReportLinks.Branch(env) is { Length: > 0 } branch)
            information.Add($"🌿 Branch — {Code(branch, 64)}");
        if (run?.Browser is { Length: > 0 } browser)
            information.Add($"🌐 Browser — {Code(BrowserName(browser), 24)}");
        if ((run?.Runner ?? RunNotification.RunnerFor(env)) is { Length: > 0 } runner)
            information.Add($"💻 Environment — {Safe(runner, 40)}");
        if (complete && run!.Duration is { } seconds && DurationAvailable(seconds))
            information.Add($"⏱ Duration — {Duration((long)Math.Round(seconds, MidpointRounding.AwayFromZero))}");
        if (information.Count > 0)
            sections.Add("⚙️ <b>Run Information</b>\n\n" + string.Join('\n', information));
        return string.Join($"\n\n{Divider}\n\n", sections);
    }

    private static string Problems(string icon, string title, int total, ProblemTest[]? problems, string suffix, int nameLength, int listLimit)
    {
        var rows = new List<string> { $"{icon} <b>{title} ({total})</b>" };
        var items = (problems ?? []).Take(Math.Min(total, listLimit)).ToArray();
        for (var index = 0; index < items.Length; index++)
            rows.Add($"{index + 1:00}. {Bold(items[index].Name, nameLength)}\n└ {Code(items[index].Reason, 48)}");
        if (total > items.Length)
            rows.Add($"Ще {total - items.Length} {suffix}…");
        return string.Join("\n\n", rows);
    }

    private static double? RoundedRateDelta(RunStatistics stats, RunBaseline? history) =>
        history is { Passed: >= 0, Failed: >= 0, PassRate: >= 0 and <= 100 }
            ? Math.Round(stats.PassRate - history.PassRate, 1, MidpointRounding.AwayFromZero) : null;

    private static string Dynamics(RunStatistics stats, double? duration, RunBaseline previous, double rate)
    {
        var passed = (long)stats.Passed - previous.Passed!.Value;
        var failed = (long)stats.Failed - previous.Failed!.Value;
        var seconds = DurationAvailable(duration) && DurationAvailable(previous.Duration)
            ? (long?)Math.Round(duration!.Value - previous.Duration!.Value, MidpointRounding.AwayFromZero) : null;
        var direction = new[] { rate, passed, -failed, (double)-(seconds ?? 0) }.FirstOrDefault(delta => delta != 0);
        var lines = new List<string> { $"{Trend(direction)} <b>Динаміка запусків</b>", "",
            Delta("Passed", passed, passed), Delta("Failed", failed, -failed) };
        if (seconds.HasValue)
            lines.Add(Delta("Duration", seconds.Value, -seconds.Value, Duration(Math.Abs(seconds.Value))));
        return string.Join('\n', lines);
    }

    private static string Delta(string label, long delta, long direction, string? magnitude = null)
    {
        var sign = delta == 0 ? "→" : delta > 0 ? "↑" : "↓";
        var color = direction == 0 ? "⚪" : direction > 0 ? "🟢" : "🔴";
        return $"{color} {label} {sign} {magnitude ?? Math.Abs(delta).ToString(NumberFormat)}";
    }

    private static string SuiteLabel(string[]? groups)
    {
        if (groups is null || groups.Length == 0)
            return "Test Automation";
        var types = new List<string>();
        if (groups.Any(group => group is "premier" or "demoqa"))
            types.Add("UI");
        if (groups.Contains("api"))
            types.Add("API");
        if (groups.Contains("unit"))
            types.Add("Unit");
        return types.Count == 0 ? "Test Automation" : types.Count == 1 ? $"{types[0]} Automation" : string.Join(" · ", types);
    }

    private static string BrowserName(string browser) => browser switch
    {
        "chromium" => "Chromium", "firefox" => "Firefox", "webkit" => "WebKit", _ => browser
    };

    private static bool DurationAvailable(double? seconds) => seconds is >= 0 and < 315_576_000_000;

    private static string Duration(long seconds)
    {
        var hours = seconds / 3600;
        var minutes = seconds / 60 % 60;
        var remaining = seconds % 60;
        return hours > 0 ? $"{hours}h {minutes}m {remaining}s" : minutes > 0 ? $"{minutes}m {remaining}s" : $"{remaining}s";
    }

    private static string Trend(double value) => value > 0 ? "📈" : value < 0 ? "📉" : "⚪";
    private static string Signed(double value) => value == 0 ? "→ 0" : value.ToString("+0.#;-0.#", NumberFormat);
    private static string Percent(double rate) => rate.ToString("0.#", NumberFormat) + "%";
    private static string Legend(int count, int total, string status) => $"<b>{count}</b> {status} · {Percent(100.0 * count / total)}";
    private static string Bold(string text, int limit) => $"<b>{Safe(text, limit)}</b>";
    private static string Code(string text, int limit) => $"<code>{Safe(text, limit)}</code>";

    private static string Safe(string text, int limit)
    {
        var singleLine = string.Concat(text.Select(character => char.IsControl(character) ? ' ' : character)).Trim();
        if (singleLine.Length <= limit)
            return WebUtility.HtmlEncode(singleLine);
        var end = char.IsHighSurrogate(singleLine[limit - 2]) ? limit - 2 : limit - 1;
        return WebUtility.HtmlEncode(singleLine[..end] + "…");
    }
}
