using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TestReporting;

// Uses the existing parser/model; exports standard TRX, never a replacement XML schema.
internal static class WorkflowReport
{
    private static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static int Generate(string source, string destination, Func<string, string?> env)
    {
        Directory.CreateDirectory(destination);
        var tests = new List<TestResult>();
        var runs = new List<TrxRun>();
        var htmlTests = new List<TestResult>();
        var issues = new List<string>();
        foreach (var group in new[] { "suite", "reporter" })
        {
            var path = Path.Combine(source, group, group + ".trx");
            try
            {
                using var stream = File.OpenRead(path);
                var run = TrxReport.Parse(stream, group);
                runs.Add(run);
                tests.AddRange(run.Tests);
                var outcome = env(group.ToUpperInvariant() + "_OUTCOME");
                if (outcome is not ("success" or "failure")) issues.Add(group + ": command did not complete.");
                if (run.Tests.Count == 0) issues.Add(group + ": zero test results.");
                if (run.ReportedTotal is not null &&
                    (!int.TryParse(run.ReportedTotal, out var count) || count != run.Tests.Count))
                    issues.Add(group + ": TRX counters do not match result rows.");
                if (run.Outcome is "Aborted" or "Error" or "Timeout" or "Canceled" or "Cancelled")
                    issues.Add(group + ": run interrupted.");
                if (outcome == "failure" && !run.Tests.Any(t => t.State is TestStatus.Failed or TestStatus.Broken))
                    issues.Add(group + ": command failed without a failed test row.");
                var safePath = Path.Combine(destination, "trx", group, group + ".trx");
                Export(path, safePath);
                using var safeStream = File.OpenRead(safePath);
                htmlTests.AddRange(TrxReport.Parse(safeStream, group).Tests.Select(test => test with { Group = SiteOf(test) }));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
            {
                issues.Add(group + ": TRX unavailable or invalid.");
            }
        }
        var totals = Totals.Of(tests);
        if (totals.Unknown > 0) issues.Add("Unknown TRX outcomes; distribution is incomplete.");
        var starts = runs.Where(r => r.Start.HasValue).Select(r => r.Start!.Value).ToArray();
        var finishes = runs.Where(r => r.Finish.HasValue).Select(r => r.Finish!.Value).ToArray();
        var start = starts.Length > 0 ? starts.Min() : RunNotification.Timestamp(env("TEST_RUN_STARTED_AT"));
        double? duration = starts.Length == runs.Count && finishes.Length == runs.Count && starts.Length > 0 && finishes.Max() >= starts.Min()
            ? (finishes.Max() - starts.Min()).TotalSeconds : null;
        File.WriteAllText(Path.Combine(destination, "index.html"),
            WebReport.Render(htmlTests.ToArray(), totals, issues, start, duration, env, ci: true));
        var observedTypes = tests.Select(TypeOf).ToHashSet();
        var types = new[] { "UI", "API", "E2E", "Unit" }.Where(observedTypes.Contains).ToArray();
        var notification = new RunNotification(RunStatistics.From(totals), issues.Count > 0, start, duration,
            types.Any(t => t is "UI" or "E2E") ? env("PLAYWRIGHT_BROWSER") : null,
            RunNotification.RunnerFor(env), ["suite", "reporter"],
            tests.Where(t => t.State == TestStatus.Failed).Select(TestDiagnostics.ForNotification).Take(20).ToArray(),
            tests.Where(t => t.State == TestStatus.Broken).Select(TestDiagnostics.ForNotification).Take(20).ToArray(), null, types);
        File.WriteAllText(Path.Combine(destination, RunNotification.FileName), JsonSerializer.Serialize(notification));
        var text = $"# Test results\n\nTotal: {totals.Total}; Passed: {totals.Passed}; Failed: {totals.Failed}; Broken: {totals.Broken}; Skipped/NotExecuted: {totals.Skipped}.\n";
        if (issues.Count > 0) text += "\nIncomplete report:\n" + string.Join('\n', issues.Select(i => "- " + i));
        var target = env("TEST_TARGET");
        if (target is "All" or "Premier" or "WordPress" or "DemoQA" or "Finmore") text += "\nSelected target: " + target + "\n";
        File.WriteAllText(Path.Combine(destination, "diagnostics.log"), string.Join('\n',
            issues.Concat(tests.Where(test => test.State is TestStatus.Failed or TestStatus.Broken)
                .Select(test => TestDiagnostics.ForNotification(test))
                .Select(problem => problem.Name + ": " + problem.Reason))));
        File.WriteAllText(Path.Combine(destination, "report.md"), text);
        if (env("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary) File.AppendAllText(summary, text);
        Console.WriteLine($"TRX summary: total={totals.Total}, passed={totals.Passed}, failed={totals.Failed}, incomplete={issues.Count > 0}");
        return issues.Count > 0 || totals.Total == 0 ? 1 : 0;
    }

    private static string SiteOf(TestResult test)
    {
        if (TypeOf(test) == "Unit") return "Unit";
        if (test.ClassName.Contains(".Finmore.", StringComparison.Ordinal)) return "Finmore";
        if (TypeOf(test) == "API") return "WordPress";
        if (test.ClassName.EndsWith(".PracticeFormTests", StringComparison.Ordinal)) return "DemoQA";
        return TypeOf(test) == "UI" ? "Premier" : "Selected suite";
    }

    private static string? TypeOf(TestResult test)
    {
        if (test.Group == "reporter" || new[] { ".ConfigurationTests", ".OwnedPostRegistryTests", ".RunPlanTests", ".SiteCatalogTests", ".ClickerTests", ".PostsApiComponentTests" }.Any(test.ClassName.EndsWith)) return "Unit";
        if (test.ClassName.EndsWith(".FinmoreAuthenticationTests", StringComparison.Ordinal)) return "E2E";
        if (new[] { ".CrudTests", ".ValidationTests", ".PerformanceTests" }.Any(test.ClassName.EndsWith)) return "API";
        if (new[] { ".HomePageTests", ".HeaderTests", ".SignInTests", ".RegistrationTests", ".PracticeFormTests", ".FinmoreLoginTests" }.Any(test.ClassName.EndsWith)) return "UI";
        return null;
    }

    internal static void Export(string source, string destination)
    {
        using var reader = XmlReader.Create(source, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var original = XDocument.Load(reader).Root!;
        if (original.Name != Ns + "TestRun") throw new XmlException("Invalid TRX root.");
        var methods = original.Element(Ns + "TestDefinitions")?.Elements(Ns + "UnitTest")
            .ToDictionary(x => (string?)x.Attribute("id") ?? "", x => SafeMethod((string?)x.Element(Ns + "TestMethod")?.Attribute("name"))) ?? [];
        var clean = new XElement(Ns + "TestRun");
        CopyAttributes(original, clean, "id");
        if (original.Element(Ns + "Times") is { } times)
        {
            var copy = new XElement(Ns + "Times");
            CopyAttributes(times, copy, "creation", "queuing", "start", "finish");
            clean.Add(copy);
        }
        var definitions = new XElement(Ns + "TestDefinitions");
        foreach (var definition in original.Element(Ns + "TestDefinitions")?.Elements(Ns + "UnitTest") ?? [])
        {
            var id = (string?)definition.Attribute("id") ?? "";
            var copy = new XElement(Ns + "UnitTest", new XAttribute("id", id), new XAttribute("name", methods[id]));
            if (definition.Element(Ns + "Execution") is { } execution)
            {
                var item = new XElement(Ns + "Execution"); CopyAttributes(execution, item, "id"); copy.Add(item);
            }
            if (definition.Element(Ns + "TestMethod") is { } method)
            {
                var className = ((string?)method.Attribute("className") ?? "Unknown").Split(',', 2)[0];
                if (!Regex.IsMatch(className, @"\A[\w.+`]+\z")) className = "Unknown";
                var exportedMethod = new XElement(Ns + "TestMethod", new XAttribute("className", className), new XAttribute("name", methods[id]));
                CopyAttributes(method, exportedMethod, "adapterTypeName");
                if ((string?)method.Attribute("codeBase") is { } codeBase)
                    exportedMethod.SetAttributeValue("codeBase", Path.GetFileName(codeBase.Replace('\\', '/')));
                copy.Add(exportedMethod);
            }
            definitions.Add(copy);
        }
        clean.Add(definitions);
        var results = new XElement(Ns + "Results");
        var variant = 0;
        foreach (var row in original.Element(Ns + "Results")?.Elements(Ns + "UnitTestResult") ?? [])
        {
            var copy = new XElement(Ns + "UnitTestResult");
            CopyAttributes(row, copy, "testId", "executionId", "testType", "testListId", "outcome", "duration", "startTime", "endTime");
            var method = methods.GetValueOrDefault((string?)row.Attribute("testId") ?? "", "Test");
            copy.SetAttributeValue("testName", $"{method} · variant {++variant}");
            // Outcome/timings/IDs are preserved; Output, ErrorInfo, attachments, values are not published.
            results.Add(copy);
        }
        clean.Add(results);
        foreach (var container in new[] { "TestEntries", "TestLists" })
        {
            if (original.Element(Ns + container) is not { } originalContainer) continue;
            var exportedContainer = new XElement(Ns + container);
            foreach (var item in originalContainer.Elements())
            {
                var exported = new XElement(item.Name);
                CopyAttributes(item, exported, "id", "testId", "executionId", "testListId");
                if (container == "TestLists") exported.SetAttributeValue("name", "Test results");
                exportedContainer.Add(exported);
            }
            clean.Add(exportedContainer);
        }
        if (original.Element(Ns + "ResultSummary") is { } summary)
        {
            var copy = new XElement(Ns + "ResultSummary"); CopyAttributes(summary, copy, "outcome");
            if (summary.Element(Ns + "Counters") is { } counters) copy.Add(new XElement(counters));
            clean.Add(copy);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        new XDocument(clean).Save(destination);
    }

    private static string SafeMethod(string? value)
    {
        var name = (value ?? "Test").Split('(', 2)[0];
        return Regex.IsMatch(name, @"\A[\w.]+\z") ? name : "Test";
    }

    private static void CopyAttributes(XElement from, XElement to, params string[] names)
    {
        foreach (var name in names) if (from.Attribute(name) is { } attribute) to.SetAttributeValue(name, attribute.Value);
    }
}
