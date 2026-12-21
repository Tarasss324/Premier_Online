using System.Globalization;
using System.Net;
using System.Text;

namespace TestReporting;

// The workflow uses this approved skill profile; existing local HTML/legacy formatting is retained.
internal static class WorkflowTelegramFormat
{
    private const string Divider = "──────────────────────";
    private static string Safe(string? value, int limit = 100)
    {
        var encoded = new StringBuilder();
        foreach (var rune in (value ?? "—").EnumerateRunes())
        {
            var part = WebUtility.HtmlEncode(rune.ToString());
            if (encoded.Length + part.Length > limit) break;
            encoded.Append(part);
        }
        return encoded.ToString();
    }
    private static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    internal static string ProgressBar(RunStatistics stats)
    {
        int[] counts = [stats.Passed, stats.Failed, stats.Skipped, stats.Broken, stats.NotExecuted];
        string[] symbols = ["🟩", "🟥", "🟦", "🟧", "⬜"];
        if (!stats.IsValid || stats.Total == 0 || stats.Other != 0) return "";
        var blocks = counts.Select(count => (int)(count * 10L / stats.Total)).ToArray();
        foreach (var i in Enumerable.Range(0, counts.Length)
                     .OrderByDescending(i => counts[i] * 10L % stats.Total).Take(10 - blocks.Sum())) blocks[i]++;
        return string.Concat(symbols.Select((symbol, i) => string.Concat(Enumerable.Repeat(symbol, blocks[i]))));
    }

    public static TelegramMessage Build(RunNotification? run, Func<string, string?> env)
    {
        var stats = run?.Statistics;
        var valid = stats is { IsValid: true };
        var job = env("TEST_JOB_RESULT");
        var artifact = ReportLinks.Https(env("REPORT_ARTIFACT_URL")) ?? ReportLinks.Https(env("TRX_ARTIFACT_URL"));
        var status = job == "cancelled" ? "⚪ CANCELLED" :
            job == "failure" || env("REPORT_DOWNLOAD_RESULT") == "failure" || valid && stats!.Failed + stats.Broken > 0 ? "🔴 FAILED" :
            !valid || run!.Incomplete || artifact is null || stats!.Total == 0 || stats.Skipped + stats.NotExecuted + stats.Other > 0 ? "🟡 WARNING" : "🟢 SUCCESS";
        var rows = new List<TelegramButton[]>();
        if (artifact is not null) rows.Add([new("📥 Download Report", artifact)]);
        if (ReportLinks.Actions(env) is { } link) rows.Add([new("🔗 GitHub Actions", link)]);
        var text = new StringBuilder();
        text.AppendLine($"🎭 <b>{Safe(env("PROJECT_NAME") ?? env("GITHUB_REPOSITORY")?.Split('/').Last() ?? "Premier Online Tests")}</b>   <b>{status}</b>");
        text.AppendLine($"{Safe(run?.TestTypes is { Length: > 0 } types ? string.Join(" · ", types) : "Test types unavailable")} · Build #{Safe(env("GITHUB_RUN_NUMBER"), 20)}");
        var start = run?.Start ?? RunNotification.Timestamp(env("TEST_RUN_STARTED_AT"));
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        text.AppendLine("\n📅 " + (start.HasValue ? TimeZoneInfo.ConvertTime(start.Value, zone).ToString("dd.MM.yyyy · HH:mm", CultureInfo.InvariantCulture) : "—"));
        text.AppendLine($"\n{Divider}\n");
        text.AppendLine($"🎯 <b>{(valid && stats!.Total > 0 ? Number(stats.PassRate) + "%" : "—")} SUCCESS RATE</b>\n");
        text.AppendLine(valid && stats!.Total > 0 && stats.Other == 0 ? ProgressBar(stats) : "Progress unavailable");
        text.AppendLine($"\n🧪 <b>{(valid ? stats!.Total.ToString(CultureInfo.InvariantCulture) : "—")}</b> Total tests\n");
        var counts = valid ? new[] { stats!.Passed, stats.Failed, stats.Skipped, stats.Broken, stats.NotExecuted } : new int[5];
        string[] icons = ["🟢", "🔴", "🔵", "🟠", "⬜"];
        string[] labels = ["Passed", "Failed", "Skipped", "Broken", "Not Executed"];
        for (var i = 0; i < 5; i++)
            text.AppendLine($"{icons[i]} <b>{(valid ? counts[i].ToString(CultureInfo.InvariantCulture) : "—")}</b> {labels[i]} · {(valid && stats!.Total > 0 ? Number(100.0 * counts[i] / stats.Total) + "%" : "—")}");
        if (!valid || run!.Incomplete) text.AppendLine("\nIncomplete results; unavailable reports are not counted as passed.");
        var blocked = env("BLOCKED_REASON") switch
        {
            "credentials" => "Required settings are unavailable.",
            "connectivity" => "The public endpoint is unavailable.",
            "configuration" => "Profile configuration could not be validated.",
            "sdk" => "SDK setup failed.", "build" => "Restore/build failed.",
            "browser" => "Browser installation failed.", "report" => "Reliable report generation failed.", _ => null
        };
        if (blocked is not null)
        {
            text.AppendLine("\nExecution blocked: " + blocked);
            string[] allowedKeys = ["WP_USER", "WP_APP_PASSWORD", "FINMORE_USER_EMAIL", "FINMORE_USER_PASSWORD", "FINMORE_ABSENT_EMAIL"];
            var missing = (env("MISSING_SETTINGS") ?? "").Split(',').Where(allowedKeys.Contains).Distinct().ToArray();
            if (missing.Length > 0) text.AppendLine("Missing settings: " + Safe(string.Join(", ", missing), 250));
        }
        if (valid && stats!.NotExecuted > 0) text.AppendLine("\nNot Executed is the TRX outcome; the adapter may include NUnit ignored/explicit tests.");
        if (valid && stats!.Other > 0) text.AppendLine("\nOther outcomes cannot be assigned to the five categories: " + stats.Other);
        text.AppendLine($"\n{Divider}\n\n⚙️ <b>Run Information</b>\n");
        text.AppendLine($"🌿 Branch — <code>{Safe(ReportLinks.Branch(env), 64)}</code>");
        text.AppendLine($"🌐 Browser — <code>{Safe(run?.Browser ?? "—", 24)}</code>");
        text.AppendLine($"💻 Environment — {Safe(run?.Runner ?? env("RUNNER_OS"), 30)} ({Safe(env("TARGET_ENVIRONMENT"), 20)})");
        text.AppendLine($"⏱ Duration — {(run?.Duration is >= 0 and < 3155760000 ? Safe(TimeSpan.FromSeconds(run.Duration.Value).ToString("g", CultureInfo.InvariantCulture), 30) : "—")}");
        var problems = (run?.Failures ?? []).Concat(run?.Broken ?? []).ToArray();
        if (problems.Length > 0)
        {
            text.AppendLine("\n🚨 <b>Failed Tests</b>");
            foreach (var problem in problems.Take(5)) text.AppendLine($"• <code>{Safe(problem.Name, 70)}</code> — {Safe(problem.Reason, 50)}");
            if (problems.Length > 5) text.AppendLine("Additional failures are listed in the report.");
        }
        if (artifact is null) text.AppendLine("\nReport unavailable");
        if (env("REPORT_DOWNLOAD_RESULT") == "failure") text.AppendLine("Summary download failed.");
        text.Append($"\n{Divider}");
        return new(text.ToString(), rows.Count > 0 ? new(rows.ToArray()) : null);
    }
}
