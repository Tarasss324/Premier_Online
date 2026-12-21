using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace TestReporting;

internal static class WebReport
{
    private const string Unavailable = "Недоступно";
    private static readonly (string Plural, string Singular)[] StatusLabels =
    [
        ("Успішні", "Успішно"), ("Неуспішні", "Помилка"), ("Пропущені", "Пропущено"),
        ("Інші", "Інший статус"), ("Невідомі", "Невідомо"), ("Перервані", "Виконання перервано")
    ];

    public static string Render(TestResult[] rows, Totals totals, List<string> issues, DateTimeOffset? start, double? elapsed,
        Func<string, string?> env, bool ci)
    {
        var (status, tone) = Overall(totals, issues);
        var metrics = new StringBuilder(Field("Усього", totals.Total.ToString()));
        int[] counts = [totals.Passed, totals.Failed, totals.Skipped, totals.Other, totals.Unknown, totals.Broken];
        var choices = new StringBuilder("<option value=\"failures\">Неуспішні та перервані</option>");
        foreach (var state in Enum.GetValues<TestStatus>())
        {
            if (state == TestStatus.Broken && totals.Broken == 0)
                continue;
            var label = StatusLabels[(int)state].Plural;
            metrics.Append(Field(label, counts[(int)state].ToString()));
            choices.Append($"<option value=\"{StateKey(state)}\">{label}</option>");
        }

        var sha = env("GITHUB_SHA") ?? "";
        var metadata = new StringBuilder(Field("Репозиторій", Redact(env("GITHUB_REPOSITORY") ?? Unavailable, env)))
            .Append(Field("Гілка", Redact(ReportLinks.Branch(env) ?? Unavailable, env)))
            .Append(Field("Коміт", Regex.IsMatch(sha, @"\A[0-9a-fA-F]{7,64}\z") ? sha[..7] : Unavailable))
            .Append(Field("Початок", start?.ToString("dd.MM.yyyy, HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture) ?? Unavailable))
            .Append(Field("Тривалість за TRX", Seconds(elapsed)));
        if (env("TEST_PROFILE") is "Unit" or "CI-Smoke" or "WordPress-All" or "DemoQA-All" or
            "Finmore-All" or "Finmore-Smoke" or "Finmore-UI" or "Finmore-E2E")
            metadata.Append(Field("Профіль запуску", env("TEST_PROFILE")!));
        if (env("TEST_TARGET") is "All" or "Premier" or "WordPress" or "DemoQA" or "Finmore")
            metadata.Append(Field("Обрана система", env("TEST_TARGET")!));
        if (env("TEST_SUITE") is "All" or "Smoke" or "Regression" or "UI" or "API" or "E2E" or "Unit" or "Unit + guest Smoke")
            metadata.Append(Field("Набір тестів", env("TEST_SUITE")!));
        if (ReportLinks.Actions(env) is { } run)
        {
            var attempt = env("GITHUB_RUN_ATTEMPT") ?? "";
            var link = ReportLinks.IsId(attempt) ? $"{run}/attempts/{attempt}" : run;
            metadata.Append($"<div><dt>Запуск</dt><dd><a href=\"{Encode(link)}\">GitHub Actions ↗</a></dd></div>");
        }

        var issueList = issues.Count == 0 ? "" :
            "<section class=\"issues\"><h2>Повнота результатів</h2><ul>" +
            string.Concat(issues.Select(issue => $"<li>{Encode(issue)}</li>")) + "</ul></section>";

        using var templateStream = typeof(WebReport).Assembly.GetManifestResourceStream("TestReporting.Report.html")!;
        using var reader = new StreamReader(templateStream);
        var template = reader.ReadToEnd().ReplaceLineEndings("\n");
        var scriptStart = template.IndexOf("<script>", StringComparison.Ordinal) + "<script>".Length;
        var scriptEnd = template.IndexOf("</script>", scriptStart, StringComparison.Ordinal);
        var scriptHash = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(template[scriptStart..scriptEnd])));
        var values = new Dictionary<string, string>
        {
            ["tone"] = tone, ["status"] = status, ["script_hash"] = scriptHash, ["metadata"] = metadata.ToString(),
            ["metrics"] = metrics.ToString(), ["issues"] = issueList, ["options"] = choices.ToString(),
            ["rows"] = string.Concat(rows.Select(row => TestRow(row, env, ci))),
            ["empty"] = rows.Length == 0 ? "<p>Немає доступних результатів тестів.</p>" : ""
        };
        return Regex.Replace(template, @"\$([a-z_]+)", match => values[match.Groups[1].Value]);
    }

    public static string Seconds(double? value) => value.HasValue ? FormattableString.Invariant($"{value:F2} с") : Unavailable;

    public static string Redact(string text, Func<string, string?> env)
    {
        string[] keys = ["TEST_USER_EMAIL", "TEST_USER_PASSWORD", "WP_USER", "WP_APP_PASSWORD",
            "TELEGRAM_BOT_TOKEN", "TELEGRAM_CHAT_ID", "GH_TOKEN"];
        foreach (var secret in keys.Select(env).OfType<string>().Where(value => value.Length > 0).OrderByDescending(value => value.Length))
            text = text.Replace(secret, "[приховано]", StringComparison.Ordinal);

        text = Regex.Replace(text, """https?://[^\s<>"']+""", "[URL приховано]", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"[\w.+-]+@[\w.-]+\.[a-z]{2,}", "[email приховано]", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|[0-9]{7,}:[A-Za-z0-9_-]{30,})\b", "[токен приховано]");
        return Regex.Replace(text, @"\b(authorization|set-cookie|cookie|password|token|api[_-]?key|secret)(\s*[:=])[^\r\n]*",
            "$1$2 [приховано]", RegexOptions.IgnoreCase);
    }

    private static string TestRow(TestResult test, Func<string, string?> env, bool ci)
    {
        var name = Encode(test.Name);
        if (test.State is TestStatus.Failed or TestStatus.Broken)
            name = $"<details><summary>{name}</summary><pre>{Encode(ErrorDetail(test.Error, env, ci))}</pre></details>";
        var outcome = test.State is TestStatus.Failed or TestStatus.Broken or TestStatus.Other && test.Outcome is not null
            ? $"<small>{Encode(test.Outcome)}</small>" : "";
        return $"<li class=\"test\" data-status=\"{StateKey(test.State)}\"><div><div class=\"test-name\">{name}</div>" +
               $"<small>{Encode(TrxReport.Suites.GetValueOrDefault(test.Group, test.Group == "reporter" ? "Reporting Unit" : test.Group))} · {Encode(test.ClassName)}</small></div>" +
               $"<span class=\"test-state\"><strong>{StatusLabels[(int)test.State].Singular}</strong>{outcome}</span>" +
               $"<span class=\"test-time\">{Seconds(test.Seconds)}</span></li>";
    }

    private static string ErrorDetail(string error, Func<string, string?> env, bool ci)
    {
        if (string.IsNullOrWhiteSpace(error))
            return "Повідомлення про помилку недоступне.";
        if (!ci)
        {
            var text = Redact(error, env).Trim();
            return text[..Math.Min(text.Length, 2_000)];
        }
        return TestDiagnostics.Classify(error)?.Description ??
               "TRX містить повідомлення про помилку. Подробиці доступні під час локального відтворення.";
    }

    private static (string Status, string Tone) Overall(Totals totals, List<string> issues) =>
        (totals.Total, totals.Failed, issues.Count, totals.Total == totals.Skipped, totals.Other, totals.Broken) switch
        {
            (0, _, 0, _, _, _) => ("Тести відсутні", "other"),
            (0, _, _, _, _, _) => ("Результати недоступні", "failed"),
            (_, > 0, _, _, _, _) => ("Є неуспішні тести", "failed"),
            (_, _, > 0, _, _, _) => ("Неповний звіт", "other"),
            (_, _, _, _, _, > 0) => ("Є перервані тести", "other"),
            (_, _, _, true, _, _) => ("Усі тести пропущено", "other"),
            (_, _, _, _, > 0, _) => ("Є інші результати", "other"),
            _ => ("Тести пройшли", "passed")
        };

    private static string Field(string name, string value) => $"<div><dt>{name}</dt><dd>{Encode(value)}</dd></div>";
    private static string StateKey(TestStatus state) => state.ToString().ToLowerInvariant();
    private static string Encode(string text) => WebUtility.HtmlEncode(text);
}
