using System.Net;
using System.Text;
using System.Xml.Linq;
using NUnit.Framework;

namespace TestReporting.Tests;

public sealed class TrxReportTests
{
    private static readonly XNamespace Trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    private string root = null!;

    [SetUp]
    public void CreateDirectory() => root = Directory.CreateTempSubdirectory("trx-report-").FullName;

    [TearDown]
    public void CleanDirectory() => Directory.Delete(root, recursive: true);

    [Test]
    public async Task SuccessfulRunIncludesCountsAndMetadata()
    {
        File.WriteAllText(ResultPath(), Fixture(Result("Case(\"argument\")", "Passed")));
        var (exit, html) = await GenerateAsync(new()
        {
            ["GITHUB_ACTIONS"] = "true", ["UNIT_OUTCOME"] = "success",
            ["GITHUB_REPOSITORY"] = "example/project", ["GITHUB_RUN_ID"] = "321", ["GITHUB_RUN_ATTEMPT"] = "2",
            ["GITHUB_SHA"] = "abcdef1234567890", ["GITHUB_HEAD_REF"] = "feature/<unsafe>"
        });
        Assert.That(exit, Is.Zero);
        foreach (var text in new[] { "Тести пройшли", "01.12.2026, 10:00:00 UTC", "5.00 с", "1.25 с", "abcdef1",
                     "example/project", "feature/&lt;unsafe&gt;", "/actions/runs/321/attempts/2",
                     "Усього</dt><dd>1", "Успішні</dt><dd>1" })
            Assert.That(html, Does.Contain(text));
        Assert.That(Output(RunNotification.FileName), Does.Contain("\"Passed\":1"));
        Assert.That(Output("baseline.json"), Does.Contain("db99a864f4c85e96c67a99786bed36a1157271db261cdf6f170fa5b01714f909"));
    }

    [Test]
    public async Task MixedRunEscapesNamesAndMasksErrors()
    {
        File.WriteAllText(ResultPath(), Fixture(
            Result("Title <script>alert(\"name\")</script> & café", "Failed",
                "<img src=x onerror=\"boom()\"> email foo@example.test\nSECRET-TEST-VALUE"),
            Result("Skipped", "NotExecuted"), Result("Completed", "Passed"), Result("Additional", "Aborted")));
        var (exit, html) = await GenerateAsync(new() { ["TEST_USER_PASSWORD"] = "SECRET-TEST-VALUE" });
        Assert.That(exit, Is.Zero);
        foreach (var text in new[] { "Є неуспішні тести", "Усього</dt><dd>4", "Успішні</dt><dd>1", "Неуспішні</dt><dd>1",
                     "Пропущені</dt><dd>1", "Перервані</dt><dd>1", "&lt;script&gt;", "&lt;img", "&amp; caf" })
            Assert.That(html, Does.Contain(text));
        foreach (var text in new[] { "<img", "foo@example.test", "SECRET-TEST-VALUE", "<script>alert" })
            Assert.That(html, Does.Not.Contain(text));
    }

    [Test]
    public async Task CiHidesTestArgumentsAndRawErrors()
    {
        File.WriteAllText(ResultPath(), Fixture(Result("Case(\"secret argument\")", "Timeout", "TimeoutException: token=secret-value")));
        var (exit, html) = await GenerateAsync(new() { ["GITHUB_ACTIONS"] = "true", ["UNIT_OUTCOME"] = "failure" });
        Assert.That(exit, Is.Zero);
        Assert.That(WebUtility.HtmlDecode(html), Does.Contain("Case · варіант 1").And.Contain("Перевищено час очікування."));
        Assert.That(html, Does.Not.Contain("secret argument").And.Not.Contain("secret-value"));
        Assert.That(Output("report.md"), Does.Not.Contain("secret argument"));
    }

    [TestCase(null, "failure", "файл TRX відсутній")]
    [TestCase("", "success", "файл TRX порожній")]
    [TestCase("<broken>", "success", "файл TRX пошкоджено")]
    [TestCase("<wrong/>", "success", "файл TRX пошкоджено")]
    [TestCase("<TestRun xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\"/>", "success", "у TRX немає результатів")]
    [TestCase(null, "skipped", "тести не стартували")]
    public async Task MissingAndInvalidInputStillProducesDiagnostics(string? content, string outcome, string reason)
    {
        if (content is not null)
            File.WriteAllText(ResultPath(), content);
        var (exit, html) = await GenerateAsync(new() { ["GITHUB_ACTIONS"] = "true", ["UNIT_OUTCOME"] = outcome });
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(html, Does.Contain("Результати недоступні").And.Contain(reason));
        Assert.That(File.Exists(Path.Combine(root, "output", "baseline.json")), Is.False);
    }

    [Test]
    public async Task UnreadableResultsAreDistinctFromMissing()
    {
        Directory.CreateDirectory(ResultPath());
        var (exit, html) = await GenerateAsync(new());
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(html, Does.Contain("не вдалося прочитати файл TRX"));
    }

    [Test]
    public async Task RetainsAvailableRowsWhenAnotherGroupIsMissing()
    {
        File.WriteAllText(ResultPath(), Fixture(Result("Case", "Passed")));
        var (exit, html) = await GenerateAsync(new() { ["GITHUB_ACTIONS"] = "true", ["UNIT_OUTCOME"] = "success", ["API_OUTCOME"] = "failure" },
            "unit", "api");
        Assert.That(exit, Is.EqualTo(1));
        Assert.That(html, Does.Contain("Неповний звіт").And.Contain("WordPress API: файл TRX відсутній").And.Contain("Успішні</dt><dd>1"));
    }

    [TestCase("0", "Completed", "⚪ NO TESTS")]
    [TestCase("1", "Completed", "🟠 BROKEN")]
    [TestCase("0", "Aborted", "🟠 BROKEN")]
    public async Task DistinguishesValidZeroFromInvalidOrInterruptedRun(string reportedTotal, string outcome, string expected)
    {
        File.WriteAllText(ResultPath(), $"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results />
              <ResultSummary outcome="{outcome}"><Counters total="{reportedTotal}"/></ResultSummary>
            </TestRun>
            """);
        var (exit, _) = await GenerateAsync(new());
        Assert.That(exit, Is.EqualTo(1));
        var snapshot = System.Text.Json.JsonSerializer.Deserialize<RunNotification>(Output(RunNotification.FileName));
        var telegram = TelegramFormat.Build(snapshot, _ => null).Text;
        Assert.That(telegram, Does.Contain(expected).And.Not.Contain("SUCCESS RATE"));
    }

    [Test]
    public void ParsesDurationAndUnknownStatus()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Fixture(Result("Case", "NewStatus", duration: "1.01:00:00"))));
        var test = TrxReport.Parse(stream, "unit").Tests.Single();
        Assert.That(test.Seconds, Is.EqualTo(90000));
        Assert.That(test.State, Is.EqualTo(TestStatus.Unknown));
    }

    private async Task<(int Exit, string Html)> GenerateAsync(Dictionary<string, string?> env, params string[] groups)
    {
        using var client = new HttpClient();
        var result = await TrxReport.GenerateAsync(new(root, Path.Combine(root, "output"), groups.Length == 0 ? ["unit"] : groups),
            env.GetValueOrDefault, client);
        return (result, Output("index.html"));
    }

    private string Output(string name) => File.ReadAllText(Path.Combine(root, "output", name));

    private string ResultPath()
    {
        Directory.CreateDirectory(Path.Combine(root, "unit"));
        return Path.Combine(root, "unit", "unit.trx");
    }

    private static string Fixture(params XElement[] tests) => new XElement(Trx + "TestRun",
        new XElement(Trx + "Times", new XAttribute("start", "2026-12-01T12:00:00+02:00"),
            new XAttribute("finish", "2026-12-01T12:00:05+02:00")),
        new XElement(Trx + "TestDefinitions", new XElement(Trx + "UnitTest", new XAttribute("id", "a"),
            new XElement(Trx + "TestMethod", new XAttribute("className", "Example.Tests, Assembly"),
                new XAttribute("name", "Case(\"argument\")")))),
        new XElement(Trx + "Results", tests)).ToString();

    private static XElement Result(string name, string outcome, string error = "", string duration = "00:00:01.25") =>
        new(Trx + "UnitTestResult", new XAttribute("testId", "a"), new XAttribute("testName", name),
            new XAttribute("outcome", outcome), new XAttribute("duration", duration),
            new XElement(Trx + "Output", new XElement(Trx + "ErrorInfo", new XElement(Trx + "Message", error))));
}
