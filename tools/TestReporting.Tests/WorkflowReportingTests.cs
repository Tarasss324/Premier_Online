using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using NUnit.Framework;

namespace TestReporting.Tests;

public sealed class WorkflowReportingTests
{
    private static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    private string root = null!;
    private Dictionary<string, string?> env = null!;

    [SetUp]
    public void SetUp()
    {
        root = Directory.CreateTempSubdirectory("workflow-report-").FullName;
        env = new()
        {
            ["REPORT_PROFILE"] = "trx", ["SUITE_OUTCOME"] = "success", ["REPORTER_OUTCOME"] = "success",
            ["TEST_JOB_RESULT"] = "success", ["GITHUB_REPOSITORY"] = "owner/tests", ["GITHUB_RUN_ID"] = "123",
            ["GITHUB_RUN_NUMBER"] = "7", ["GITHUB_REF_NAME"] = "main", ["RUNNER_OS"] = "Linux",
            ["PLAYWRIGHT_BROWSER"] = "chromium", ["TARGET_ENVIRONMENT"] = "STAGE",
            ["TRX_ARTIFACT_URL"] = "https://github.com/owner/tests/actions/runs/123/artifacts/456"
        };
    }

    [TearDown]
    public void TearDown() => Directory.Delete(root, true);

    [Test]
    public void ExportPreservesActualResultsButRemovesSensitivePayloads()
    {
        var input = Path.Combine(root, "input.trx");
        File.WriteAllText(input, Fixture("Passed", "Example.Tests.Case(\"PRIVATE-VALUE\")"));
        var output = Path.Combine(root, "export", "result.trx");
        WorkflowReport.Export(input, output);
        var xml = File.ReadAllText(output);
        Assert.That(xml, Does.Not.Contain("PRIVATE-VALUE").And.Not.Contain("Output").And.Not.Contain("Attachments").And.Not.Contain("TestSettings"));
        using var sourceStream = File.OpenRead(input);
        var source = TrxReport.Parse(sourceStream, "suite");
        using var stream = File.OpenRead(output);
        var exported = TrxReport.Parse(stream, "suite");
        Assert.That(exported.Tests.Select(t => (t.State, t.Seconds)), Is.EqualTo(source.Tests.Select(t => (t.State, t.Seconds))));
        Assert.That(XDocument.Parse(xml).Descendants(Ns + "UnitTestResult").Single().Attribute("testId")!.Value, Is.EqualTo("id-1"));
    }

    [Test]
    public void ExportRejectsExternalEntities()
    {
        var input = Path.Combine(root, "input.trx");
        File.WriteAllText(input, "<!DOCTYPE x [<!ENTITY test SYSTEM 'file:///private/secret'>]><x>&test;</x>");
        Assert.Throws<XmlException>(() => WorkflowReport.Export(input, Path.Combine(root, "out.trx")));
    }

    [Test]
    public void WorkflowSummaryIncludesFinmoreE2eAndReporterWithStandaloneHtml()
    {
        WriteGroup("suite", Fixture("Passed", "TestProject.Tests.Finmore.FinmoreAuthenticationTests"));
        WriteGroup("reporter", Fixture("Passed", "TestReporting.Tests.WorkflowTests"));
        var output = Path.Combine(root, "output");
        Assert.That(WorkflowReport.Generate(root, output, env.GetValueOrDefault), Is.Zero);
        var summary = JsonSerializer.Deserialize<RunNotification>(File.ReadAllText(Path.Combine(output, RunNotification.FileName)))!;
        Assert.That(summary.Statistics.Total, Is.EqualTo(2));
        Assert.That(summary.TestTypes, Is.EqualTo(new[] { "E2E", "Unit" }));
        Assert.That(summary.Browser, Is.EqualTo("chromium"));
        Assert.That(File.Exists(Path.Combine(output, "index.html")), Is.True);
        Assert.That(Directory.GetFiles(Path.Combine(output, "trx"), "*.trx", SearchOption.AllDirectories).Length, Is.EqualTo(2));
    }

    [Test]
    public void WorkflowHtmlContainsResultsWithoutRawPrivatePayloads()
    {
        WriteGroup("suite", Fixture("Failed", "Example.Tests.Case(\"PRIVATE-VALUE\")"));
        WriteGroup("reporter", Fixture("Passed", "TestReporting.Tests.WorkflowTests"));
        var output = Path.Combine(root, "output");
        Assert.That(WorkflowReport.Generate(root, output, env.GetValueOrDefault), Is.Zero);
        var html = File.ReadAllText(Path.Combine(output, "index.html"));
        Assert.That(html, Does.Contain("<!DOCTYPE html>").IgnoreCase);
        Assert.That(html, Does.Not.Contain("PRIVATE-VALUE"));
        Assert.That(html, Does.Contain("Method"));
        Assert.That(html, Does.Not.Contain("<script src="));
    }

    [Test]
    public void WorkflowReportIdentifiesSelectedSiteAndExportsOnlySafeFailureDiagnostics()
    {
        env["TEST_TARGET"] = "Finmore"; env["TEST_SUITE"] = "E2E"; env["TEST_PROFILE"] = "Finmore-E2E";
        WriteGroup("suite", Fixture("Failed", "TestProject.Tests.Finmore.FinmoreAuthenticationTests"));
        WriteGroup("reporter", Fixture("Passed", "TestReporting.Tests.WorkflowTests"));
        var output = Path.Combine(root, "output");
        Assert.That(WorkflowReport.Generate(root, output, env.GetValueOrDefault), Is.Zero);
        var html = File.ReadAllText(Path.Combine(output, "index.html"));
        Assert.That(html, Does.Contain("Finmore-E2E"));
        Assert.That(File.ReadAllText(Path.Combine(output, "report.md")), Does.Contain("Selected target: Finmore"));
        var diagnostics = File.ReadAllText(Path.Combine(output, "diagnostics.log"));
        Assert.That(diagnostics, Does.Contain("Method"));
        Assert.That(diagnostics, Does.Not.Contain("PRIVATE-VALUE"));
    }

    [TestCase("credentials"), TestCase("connectivity"), TestCase("sdk"), TestCase("build"), TestCase("browser"), TestCase("report")]
    public void BlockedExecutionNotificationKeepsFailureAndOnlyAllowedSettingNames(string reason)
    {
        env["TEST_JOB_RESULT"] = "failure"; env["BLOCKED_REASON"] = reason;
        env["MISSING_SETTINGS"] = "FINMORE_USER_EMAIL,synthetic-private-value,FINMORE_USER_PASSWORD=synthetic-private-value";
        var run = new RunNotification(new(0, 0, 0, 0, 0, 0, 0), true, null, null, null, "Linux", [], [], [], null);
        var message = WorkflowTelegramFormat.Build(run, env.GetValueOrDefault);
        Assert.That(message.Text, Does.Contain("FAILED").And.Contain("Execution blocked:"));
        Assert.That(message.Text, Does.Contain("FINMORE_USER_EMAIL").And.Not.Contain("synthetic-private-value"));
        Assert.That(message.Text, Does.Not.Contain("Failed Tests"));
    }

    [Test]
    public void MissingTrxRetainsAvailableResultsAndFailsReporting()
    {
        WriteGroup("suite", Fixture("Passed"));
        var output = Path.Combine(root, "output");
        Assert.That(WorkflowReport.Generate(root, output, env.GetValueOrDefault), Is.EqualTo(1));
        var summary = JsonSerializer.Deserialize<RunNotification>(File.ReadAllText(Path.Combine(output, RunNotification.FileName)))!;
        Assert.That(summary.Incomplete, Is.True);
        Assert.That(summary.Statistics.Passed, Is.EqualTo(1));
    }

    [Test]
    public void NoTrxStillProducesHonestUnavailableSummary()
    {
        var output = Path.Combine(root, "output");
        Assert.That(WorkflowReport.Generate(root, output, env.GetValueOrDefault), Is.EqualTo(1));
        var run = JsonSerializer.Deserialize<RunNotification>(File.ReadAllText(Path.Combine(output, RunNotification.FileName)))!;
        Assert.That(run.Statistics.Total, Is.Zero);
        Assert.That(run.Incomplete, Is.True);
    }

    [TestCase(10, 0, 0, 0, 0, 10, "success", "🟢 SUCCESS")]
    [TestCase(9, 0, 1, 0, 0, 10, "success", "🟡 WARNING")]
    [TestCase(9, 0, 0, 0, 1, 10, "success", "🟡 WARNING")]
    [TestCase(9, 1, 0, 0, 0, 10, "failure", "🔴 FAILED")]
    [TestCase(9, 0, 0, 1, 0, 10, "success", "🔴 FAILED")]
    [TestCase(10, 0, 0, 0, 0, 10, "failure", "🔴 FAILED")]
    [TestCase(10, 0, 0, 0, 0, 10, "cancelled", "⚪ CANCELLED")]
    [TestCase(0, 0, 0, 0, 0, 0, "success", "🟡 WARNING")]
    public void WorkflowStatusUsesTestsAndInfrastructure(int passed, int failed, int skipped, int broken, int notExecuted, int total, string job, string status)
    {
        env["TEST_JOB_RESULT"] = job;
        var message = Message(new(passed, failed, skipped, broken, notExecuted, 0, total));
        Assert.That(message.Text, Does.Contain(status));
        foreach (var label in new[] { "Passed", "Failed", "Skipped", "Broken", "Not Executed" })
            Assert.That(message.Text, Does.Contain("</b> " + label + " · "));
    }

    [Test]
    public void SkillReferenceExampleHasCorrectWarningRateAndTenSegments()
    {
        var message = Message(new(72, 0, 0, 0, 1, 0, 73));
        Assert.That(message.Text, Does.Contain("98.6% SUCCESS RATE").And.Contain("🟡 WARNING").And.Contain(string.Concat(Enumerable.Repeat("🟩", 10))));
        Assert.That(message.Text, Does.Not.Contain("Full Report").And.Not.Contain("Динаміка"));
    }

    [Test]
    public void RoundedBarDoesNotInventAnExtraFailureSegment()
    {
        var message = Message(new(99, 1, 0, 0, 0, 0, 100));
        Assert.That(message.Text, Does.Contain("🔴 FAILED").And.Contain(string.Concat(Enumerable.Repeat("🟩", 10))));
        Assert.That(WorkflowTelegramFormat.ProgressBar(new(99, 1, 0, 0, 0, 0, 100)), Does.Not.Contain("🟥"));
    }

    [TestCase("TRX_ARTIFACT_URL")]
    [TestCase("REPORT_ARTIFACT_URL")]
    public void UsesOnlyRealReportAndRunUrlsOnSeparateRows(string artifactKey)
    {
        env.Remove("TRX_ARTIFACT_URL");
        env[artifactKey] = "https://github.com/owner/tests/actions/runs/123/artifacts/456";
        env["WEB_REPORT_URL"] = "https://example.test/legacy";
        var message = Message(new(1, 0, 0, 0, 0, 0, 1));
        Assert.That(message.Keyboard!.Rows.Length, Is.EqualTo(2));
        Assert.That(message.Keyboard.Rows.All(row => row.Length == 1), Is.True);
        Assert.That(message.Keyboard.Rows[0][0].Text, Is.EqualTo("📥 Download Report"));
        Assert.That(message.Keyboard.Rows[0][0].Url, Is.EqualTo(env[artifactKey]));
        Assert.That(message.Keyboard.Rows[1][0].Text, Is.EqualTo("🔗 GitHub Actions"));
        Assert.That(message.Text, Does.Not.Contain("Report unavailable"));
    }

    [Test]
    public void MissingArtifactAndBuildFailureCannotBecomeSuccess()
    {
        env["TEST_JOB_RESULT"] = "failure";
        env.Remove("TRX_ARTIFACT_URL");
        var message = TelegramFormat.Build(null, env.GetValueOrDefault);
        Assert.That(message.Text, Does.Contain("🔴 FAILED").And.Contain("Report unavailable").And.Not.Contain("0%</b>"));
        Assert.That(message.Keyboard!.Rows.Length, Is.EqualTo(1));
        Assert.That(message.Keyboard.Rows[0][0].Text, Is.EqualTo("🔗 GitHub Actions"));
    }

    [Test]
    public void MissingArtifactWarnsEvenWhenAllTestsPassed()
    {
        env.Remove("TRX_ARTIFACT_URL");
        Assert.That(Message(new(1, 0, 0, 0, 0, 0, 1)).Text, Does.Contain("🟡 WARNING").And.Contain("Report unavailable"));
    }

    [Test]
    public void SummaryDownloadFailureCannotBeHiddenByPassingStatistics()
    {
        env["REPORT_DOWNLOAD_RESULT"] = "failure";
        Assert.That(Message(new(1, 0, 0, 0, 0, 0, 1)).Text, Does.Contain("🔴 FAILED").And.Contain("Summary download failed"));
    }

    [Test]
    public void LongUnsafeMetadataDoesNotBreakHtmlOrMessageLimit()
    {
        env["GITHUB_REF_NAME"] = string.Concat(Enumerable.Repeat("<&🟢", 3000));
        env["PROJECT_NAME"] = env["GITHUB_REF_NAME"];
        var unsafeText = env["GITHUB_REF_NAME"]!;
        var run = Run(new(0, 10, 0, 0, 0, 0, 10)) with
        {
            Failures = Enumerable.Repeat(new ProblemTest(unsafeText, unsafeText), 20).ToArray()
        };
        var message = TelegramFormat.Build(run, env.GetValueOrDefault);
        Assert.That(message.Text.Length, Is.LessThanOrEqualTo(4096));
        Assert.DoesNotThrow(() => XDocument.Parse("<root>" + message.Text + "</root>"));
    }

    private TelegramMessage Message(RunStatistics stats) => TelegramFormat.Build(Run(stats), env.GetValueOrDefault);
    private static RunNotification Run(RunStatistics stats) => new(stats, false,
        new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), 3, "chromium", "Ubuntu", ["suite"], [], [], null, ["UI", "API", "E2E", "Unit"]);
    private void WriteGroup(string group, string text)
    {
        Directory.CreateDirectory(Path.Combine(root, group));
        File.WriteAllText(Path.Combine(root, group, group + ".trx"), text);
    }
    private static string Fixture(string outcome, string klass = "TestProject.Tests.ConfigurationTests") => $"""
        <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010" id="run">
          <Times start="2026-12-20T12:00:00Z" finish="2026-12-20T12:00:03Z"/>
          <TestSettings name="PRIVATE-VALUE"/>
          <TestDefinitions><UnitTest id="id-1" name="PRIVATE-VALUE"><TestMethod className="{System.Net.WebUtility.HtmlEncode(klass)}" name="Method(&quot;PRIVATE-VALUE&quot;)"/></UnitTest></TestDefinitions>
          <Results><UnitTestResult testId="id-1" testName="PRIVATE-VALUE" duration="00:00:01" outcome="{outcome}">
            <Output><ErrorInfo><Message>PRIVATE-VALUE</Message></ErrorInfo><StdOut>PRIVATE-VALUE</StdOut></Output>
            <Attachments>PRIVATE-VALUE</Attachments>
          </UnitTestResult></Results>
          <ResultSummary outcome="Completed"><Counters total="1" passed="1"/></ResultSummary>
        </TestRun>
        """;
}
