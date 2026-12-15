using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TestReporting;

internal enum TestStatus { Passed, Failed, Skipped, Other, Unknown, Broken }

internal sealed record TestResult(
    string Group, string Name, string ClassName, string? Method, TestStatus State,
    string? Outcome, double? Seconds, string Error);

internal sealed record TrxRun(
    IReadOnlyList<TestResult> Tests, DateTimeOffset? Start, DateTimeOffset? Finish, string? Outcome, string? ReportedTotal);

internal sealed record Totals(int Passed, int Failed, int Skipped, int Other, int Unknown, int Total, int Broken, int NotExecuted)
{
    public static Totals Of(IReadOnlyCollection<TestResult> tests) => new(
        tests.Count(test => test.State == TestStatus.Passed), tests.Count(test => test.State == TestStatus.Failed),
        tests.Count(test => test.State == TestStatus.Skipped), tests.Count(test => test.State == TestStatus.Other),
        tests.Count(test => test.State == TestStatus.Unknown), tests.Count, tests.Count(test => test.State == TestStatus.Broken),
        tests.Count(test => test.State == TestStatus.Skipped && test.Outcome == "NotExecuted"));
}

internal sealed record ReportOptions(string Results, string Output, IReadOnlyList<string> Groups)
{
    public static ReportOptions Parse(string[] args)
    {
        var results = "results";
        var output = "test-report";
        var groups = new List<string>();
        for (var index = 0; index < args.Length;)
        {
            var option = args[index++];
            if (option is "--results" or "--output" && index < args.Length && !args[index].StartsWith("--"))
            {
                if (option == "--results")
                    results = args[index++];
                else
                    output = args[index++];
            }
            else if (option == "--groups")
            {
                var first = index;
                while (index < args.Length && !args[index].StartsWith("--"))
                {
                    var group = args[index++];
                    if (!TrxReport.Suites.ContainsKey(group))
                        throw new ReportingException("Test groups must be selected from premier, demoqa, api and unit.");
                    groups.Add(group);
                }
                if (index == first)
                    throw new ReportingException("--groups requires at least one test group.");
            }
            else
                throw new ReportingException("Invalid report arguments. Use --results PATH, --output PATH or --groups GROUP ...");
        }
        return new(results, output, groups.Count == 0 ? TrxReport.Suites.Keys.ToArray() : groups.Distinct().ToArray());
    }
}

internal static class TrxReport
{
    public static readonly IReadOnlyDictionary<string, string> Suites = new Dictionary<string, string>
    {
        ["premier"] = "UI Premier Online", ["demoqa"] = "UI DemoQA", ["api"] = "WordPress API", ["unit"] = "Configuration unit"
    };

    private static readonly XNamespace Trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    private static readonly JsonSerializerOptions SignatureJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static TrxRun Parse(Stream stream, string group)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var root = XDocument.Load(reader).Root!;
        if (root.Name != Trx + "TestRun")
            throw new XmlException("Invalid TRX root.");

        var methods = new Dictionary<string, XElement>();
        foreach (var definition in root.Element(Trx + "TestDefinitions")?.Elements(Trx + "UnitTest") ?? [])
        {
            if (definition.Attribute("id")?.Value is { } id && definition.Element(Trx + "TestMethod") is { } method)
                methods[id] = method;
        }

        var tests = new List<TestResult>();
        foreach (var row in root.Element(Trx + "Results")?.Elements(Trx + "UnitTestResult") ?? [])
        {
            methods.TryGetValue((string?)row.Attribute("testId") ?? "", out var method);
            var className = ((string?)method?.Attribute("className") ?? "Н/Д").Split(',', 2)[0];
            var outcome = (string?)row.Attribute("outcome");
            var state = outcome switch
            {
                "Passed" => TestStatus.Passed,
                "Failed" => TestStatus.Failed,
                "NotExecuted" or "Skipped" or "Ignored" => TestStatus.Skipped,
                "Error" or "Timeout" or "Aborted" or "NotRunnable" or "PassedButRunAborted" or "Disconnected" or
                    "Canceled" or "Cancelled" or "InProgress" or "Pending" => TestStatus.Broken,
                "Inconclusive" or "Warning" => TestStatus.Other,
                _ => TestStatus.Unknown
            };
            var error = row.Element(Trx + "Output")?.Element(Trx + "ErrorInfo")?.Element(Trx + "Message")?.Value ?? "";
            var duration = TimeSpan.TryParse((string?)row.Attribute("duration"), CultureInfo.InvariantCulture, out var span) &&
                           span >= TimeSpan.Zero ? (double?)span.TotalSeconds : null;
            tests.Add(new(group, (string?)row.Attribute("testName") ?? "Н/Д", className,
                (string?)method?.Attribute("name"), state, state == TestStatus.Unknown ? null : outcome, duration, error));
        }

        var times = root.Element(Trx + "Times");
        var summary = root.Element(Trx + "ResultSummary");
        return new(tests, Timestamp((string?)times?.Attribute("start")), Timestamp((string?)times?.Attribute("finish")),
            (string?)summary?.Attribute("outcome"), (string?)summary?.Element(Trx + "Counters")?.Attribute("total"));
    }

    public static async Task<int> GenerateAsync(ReportOptions options, Func<string, string?> env, HttpClient client)
    {
        var tra = new List<TrxRun>();
        var issues = new List<string>();
        var ci = env("GITHUB_ACTIONS") == "true";
        foreach (var group in options.Groups)
            ReadGroup(options.Results, group, env(group.ToUpperInvariant() + "_OUTCOME"), ci, tra, issues);

        var raw = tra.SelectMany(run => run.Tests).ToArray();
        var totals = Totals.Of(raw);
        if (totals.Unknown > 0)
            issues.Add($"Невідомих статусів: {totals.Unknown}; вони не зараховані до успішних.");
        var start = tra.Min(run => run.Start);
        var complete = tra.Where(run => run.Start.HasValue && run.Finish >= run.Start).ToArray();
        var elapsed = (complete.Max(run => run.Finish) - complete.Min(run => run.Start))?.TotalSeconds;
        var rows = DisplayRows(raw, ci, env);

        Directory.CreateDirectory(options.Output);
        var baseline = Path.Combine(options.Output, "baseline.json");
        File.Delete(baseline);
        File.WriteAllText(Path.Combine(options.Output, "index.html"), WebReport.Render(rows, totals, issues, start, elapsed, env, ci));

        var signature = Signature(raw);
        var stats = RunStatistics.From(totals);
        var browser = RunNotification.BrowserFor(options.Groups, env);
        var notificationDuration = tra.Any(run => run.Tests.Count > 0 && (run.Start is null || run.Finish is null || run.Finish < run.Start))
            ? null : elapsed;
        var current = new RunBaseline(signature, stats.PassRate, totals.Passed, totals.Failed, notificationDuration, browser);
        var previous = issues.Count == 0 && totals.Total > 0 ? await Baseline.FindAsync(client, env, signature, browser) : null;
        var notification = new RunNotification(stats, issues.Count > 0, start ?? RunNotification.Timestamp(env("TEST_RUN_STARTED_AT")),
            notificationDuration, browser, RunNotification.RunnerFor(env), options.Groups.ToArray(),
            raw.Where(test => test.State == TestStatus.Failed).Take(5).Select(TestDiagnostics.ForNotification).ToArray(),
            raw.Where(test => test.State == TestStatus.Broken).Take(5).Select(TestDiagnostics.ForNotification).ToArray(), previous);
        File.WriteAllText(Path.Combine(options.Output, RunNotification.FileName), JsonSerializer.Serialize(notification));
        WriteMarkdown(options, rows, totals, issues, elapsed, previous, env);
        if (issues.Count == 0 && totals.Total > 0)
            File.WriteAllText(baseline, JsonSerializer.Serialize(current));

        Console.WriteLine($"TRX report: total={totals.Total}, passed={totals.Passed}, failed={totals.Failed}, skipped={totals.Skipped}, broken={totals.Broken}, other={totals.Other}, unknown={totals.Unknown}");
        foreach (var issue in issues)
            Console.WriteLine($"Report issue: {issue}");
        return issues.Count > 0 || totals.Total == 0 ? 1 : 0;
    }

    private static void ReadGroup(string results, string group, string? outcome, bool ci, List<TrxRun> runs, List<string> issues)
    {
        var title = Suites[group];
        if (outcome is "skipped" or "cancelled")
        {
            issues.Add($"{title}: {(outcome == "skipped" ? "тести не стартували" : "тестування скасовано")}");
            return;
        }

        TrxRun run;
        try
        {
            using var stream = File.OpenRead(Path.Combine(results, group, group + ".trx"));
            if (stream.Length == 0)
            {
                issues.Add($"{title}: файл TRX порожній");
                return;
            }
            run = Parse(stream, group);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            issues.Add($"{title}: файл TRX відсутній");
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            issues.Add($"{title}: не вдалося прочитати файл TRX");
            return;
        }
        catch (XmlException)
        {
            issues.Add($"{title}: файл TRX пошкоджено або його формат не підтримується");
            return;
        }

        runs.Add(run);
        if (ci && outcome is not ("success" or "failure"))
            issues.Add($"{title}: результат команди тестування недоступний");
        else if (run.ReportedTotal is not null && (!int.TryParse(run.ReportedTotal, NumberStyles.None, CultureInfo.InvariantCulture, out var total) || total != run.Tests.Count))
            issues.Add($"{title}: кількість рядків TRX не збігається з лічильником запуску");
        else if (run.Outcome is "Aborted" or "Error" or "Timeout" or "Canceled" or "Cancelled" or "Disconnected" or "PassedButRunAborted" or "InProgress" or "Pending" or "NotRunnable")
            issues.Add($"{title}: виконання групи перервано");
        else if (run.Tests.Count == 0 && (outcome == "failure" || run.ReportedTotal != "0" ||
                                         run.Outcome is not ("Completed" or "Passed" or "NotExecuted")))
            issues.Add($"{title}: у TRX немає результатів тестів");
        else if ((outcome == "failure" || run.Outcome == "Failed") &&
                 !run.Tests.Any(test => test.State is TestStatus.Failed or TestStatus.Broken))
            issues.Add($"{title}: команда тестування завершилась помилкою, у TRX немає неуспішних тестів");
    }

    private static DateTimeOffset? Timestamp(string? value) =>
        value is not null && Regex.IsMatch(value, @"(?:Z|[+-]\d{2}:\d{2})\z") &&
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var date) ? date : null;

    private static TestResult[] DisplayRows(TestResult[] rows, bool ci, Func<string, string?> env)
    {
        if (!ci)
            return rows.Select(row => row with { Name = WebReport.Redact(row.Name, env), ClassName = WebReport.Redact(row.ClassName, env) }).ToArray();

        var cases = new Dictionary<(string Group, string Class, string Name), int>();
        return rows.Select(row =>
        {
            var method = row.Method ?? "";
            var name = Identifier(method.Split('(', 2)[0]);
            var className = Identifier(row.ClassName);
            var key = (row.Group, className, name);
            var count = cases.GetValueOrDefault(key) + 1;
            cases[key] = count;
            return row with { Name = method.Contains('(') || count > 1 ? $"{name} · варіант {count}" : name, ClassName = className };
        }).ToArray();
    }

    private static string Identifier(string value) =>
        Regex.IsMatch(value, @"\A[\w.+`]+\z") ? value : "Недоступно";

    internal static string Signature(IEnumerable<TestResult> tests)
    {
        // Keep compatibility with matching baselines produced by the former TRX reporter.
        var parts = tests.OrderBy(row => row.Group, StringComparer.Ordinal).ThenBy(row => row.ClassName, StringComparer.Ordinal)
            .ThenBy(row => row.Name, StringComparer.Ordinal)
            .Select(row => "[" + string.Join(", ", new[] { row.Group, row.ClassName, row.Name }
                .Select(value => JsonSerializer.Serialize(value, SignatureJson))) + "]");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("[" + string.Join(", ", parts) + "]")));
    }

    private static void WriteMarkdown(ReportOptions options, TestResult[] rows, Totals totals, List<string> issues,
        double? elapsed, RunBaseline? previous, Func<string, string?> env)
    {
        const string header = "| Група | Успішні | Неуспішні | Пропущені | Інші / невідомі | Всього |\n|---|---:|---:|---:|---:|---:|";
        var state = issues.Count > 0 ? "неповний" : totals.Failed + totals.Broken > 0 ? "є помилки" : "результати зібрано";
        var markdown = new StringBuilder($"# Звіт автотестів\n\n**Статус: {state}**\n\n{header}\n");
        TableRow(markdown, "Загалом", totals);
        var groups = options.Groups.ToDictionary(group => group, group => Totals.Of(rows.Where(row => row.Group == group).ToArray()));
        foreach (var (group, count) in groups)
            TableRow(markdown, Suites[group], count);
        var ui = Totals.Of(rows.Where(row => row.Group is "premier" or "demoqa").ToArray());
        TableRow(markdown, "UI разом", ui);
        TableRow(markdown, "API разом", groups.GetValueOrDefault("api") ?? Totals.Of([]));
        TableRow(markdown, "Chromium (UI)", ui);
        markdown.AppendLine($"\n## Класи\n\n{header}");
        foreach (var group in rows.GroupBy(row => row.ClassName).OrderBy(group => group.Key, StringComparer.Ordinal))
            TableRow(markdown, group.Key, Totals.Of(group.ToArray()));

        if (totals.Total > 0)
        {
            var blocks = (int)Math.Round(totals.Passed * 10.0 / totals.Total, MidpointRounding.AwayFromZero);
            var bars = string.Concat(Enumerable.Repeat("🟩", blocks).Concat(Enumerable.Repeat("🟥", 10 - blocks)));
            markdown.AppendLine($"\n{bars} {Percent(totals.Passed, totals.Total)}\n");
            markdown.AppendLine("Червоне охоплює всі неуспішні, пропущені та інші результати. Сегменти округлено.");
        }

        var timed = rows.Where(row => row.Seconds.HasValue).OrderByDescending(row => row.Seconds).ToArray();
        markdown.AppendLine($"\nСередня тривалість тесту: {WebReport.Seconds(timed.Average(row => row.Seconds))}.");
        markdown.AppendLine($"Тривалість за TRX: {WebReport.Seconds(elapsed)}.");
        markdown.AppendLine("\n## П’ять найповільніших");
        foreach (var row in timed.Take(5))
            markdown.AppendLine($"- {MarkdownText(row.Name)}: {WebReport.Seconds(row.Seconds)}");
        if (timed.Length == 0)
            markdown.AppendLine("Н/Д");
        markdown.AppendLine("\n## Неуспішні тести");
        foreach (var row in rows.Where(row => row.State is TestStatus.Failed or TestStatus.Broken))
            markdown.AppendLine($"- {MarkdownText(row.Name)}");
        if (totals.Failed + totals.Broken == 0)
            markdown.AppendLine("Немає за доступними звітами.");

        var rate = totals.Total > 0 ? 100.0 * totals.Passed / totals.Total : 0;
        if (previous is not null)
        {
            var delta = rate - previous.PassRate;
            markdown.AppendLine(FormattableString.Invariant($"\nПопередній pass rate: {previous.PassRate:F1}%. Зміна pass rate: {delta:+0.0;-0.0;+0.0} п.п."));
        }
        else
            markdown.AppendLine("\nПорівняння недоступне: не знайдено зіставного повного запуску.");
        markdown.AppendLine("\n## Обмеження");
        foreach (var issue in issues.Count > 0 ? issues : ["Порівняння враховує тип події, гілку, склад тестів і браузер поточного запуску."])
            markdown.AppendLine("- " + issue);

        File.WriteAllText(Path.Combine(options.Output, "report.md"), markdown.ToString());
        if (env("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
            File.AppendAllText(summary, markdown.ToString());
    }

    private static string Percent(int value, int total) => total == 0 ? "Н/Д" : FormattableString.Invariant($"{100.0 * value / total:F1}%");
    private static string MarkdownText(string text) => WebUtility.HtmlEncode(text).Replace("|", "\\|").Replace('\n', ' ').Replace('\r', ' ');

    private static void TableRow(StringBuilder table, string title, Totals n) =>
        table.AppendLine($"| {MarkdownText(title)} | {n.Passed} ({Percent(n.Passed, n.Total)}) | {n.Failed + n.Broken} ({Percent(n.Failed + n.Broken, n.Total)}) | {n.Skipped} ({Percent(n.Skipped, n.Total)}) | {n.Other + n.Unknown} | {n.Total} |");
}
