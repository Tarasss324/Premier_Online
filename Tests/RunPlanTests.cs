using System.Diagnostics;
using System.Text.Json;
using NUnit.Framework;
using TestProject.Config;

namespace TestProject.Tests;

[TestFixture, Category("Unit")]
public sealed class RunPlanTests
{
    private static string Module => Path.Combine(TestConfig.FindProjectDirectory()!, "tools", "ci", "Test-RunPlan.psm1");

    [TestCase("All", "All", "")]
    [TestCase("Premier", "All", "TestCategory=Premier")]
    [TestCase("WordPress", "API", "TestCategory=WordPress&TestCategory=API")]
    [TestCase("All", "API", "TestCategory=API")]
    [TestCase("Finmore", "E2E", "TestCategory=Finmore&TestCategory=E2E")]
    [TestCase("DemoQA", "UI", "TestCategory=DemoQA&TestCategory=UI")]
    [TestCase("Premier", "Unit", "TestCategory=Unit")]
    [TestCase("wordpress", "api", "TestCategory=WordPress&TestCategory=API")]
    public async Task TargetAndSuiteComposeRunnerFilterAsync(string target, string suite, string filter)
    {
        var result = await PlanAsync(target, suite);
        Assert.That(result.Exit, Is.Zero, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        Assert.That(json.RootElement.GetProperty("Filter").GetString(), Is.EqualTo(filter));
    }

    [TestCase("Premier", "API")]
    [TestCase("DemoQA", "E2E")]
    [TestCase("WordPress", "Smoke")]
    [TestCase("Invented", "All")]
    public async Task UnsupportedSelectionFailsBeforeTestExecutionAsync(string target, string suite)
    {
        var result = await PlanAsync(target, suite);
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Output, Is.Empty);
    }

    [TestCase("WordPress", "API", "WordPress", "WP_USER,WP_APP_PASSWORD")]
    [TestCase("DemoQA", "All", "DemoQA", "")]
    [TestCase("Finmore", "E2E", "Finmore", "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD")]
    [TestCase("Premier", "UI", "Premier", "TEST_USER_EMAIL,TEST_USER_PASSWORD")]
    public async Task SelectedTargetNeedsNoOtherSystemCredentialsAsync(string target, string suite, string expectedTarget, string keys)
    {
        var result = await PlanAsync(target, suite);
        Assert.That(result.Exit, Is.Zero, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        Assert.That(json.RootElement.GetProperty("Targets").EnumerateArray().Select(x => x.GetString()), Is.EqualTo(new[] { expectedTarget }));
        Assert.That(json.RootElement.GetProperty("RequiredSettings").EnumerateArray().Select(x => x.GetString()),
            Is.EqualTo(keys.Length == 0 ? [] : keys.Split(',')));
    }

    [TestCase("DemoQA", false)]
    [TestCase("WordPress", true)]
    [TestCase("Finmore", false)]
    [TestCase("Premier", true)]
    [TestCase("All", true)]
    public async Task OperationsConfirmationIsRequiredOnlyForSelectedPersistentSystemsAsync(string target, bool required)
    {
        var result = await PlanAsync(target, "All");
        Assert.That(result.Exit, Is.Zero, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        Assert.That(json.RootElement.GetProperty("NeedsOperations").GetBoolean(), Is.EqualTo(required));
    }

    [Test]
    public async Task LocalEnvironmentParserRespectsQuotesAndProcessPrecedenceAsync()
    {
        var root = Directory.CreateTempSubdirectory("run-plan-env-").FullName;
        try
        {
            var first = Path.Combine(root, ".env"); var second = Path.Combine(root, ".env.prod");
            await File.WriteAllTextAsync(first, "QA_FIXTURE_VALUE='base quoted value'\nQA_FIXTURE_PROCESS=file-value\nQA_FIXTURE_NOT_SELECTED=not-imported\n");
            await File.WriteAllTextAsync(second, "QA_FIXTURE_VALUE=\"profile quoted value\"\n");
            var result = await RunAsync("""
                Import-LocalTestSettings -Keys @('QA_FIXTURE_VALUE','QA_FIXTURE_PROCESS') -Files @($env:QA_FIRST,$env:QA_SECOND) -AssemblyDirectory $env:QA_ASSEMBLIES
                @{ Value=$env:QA_FIXTURE_VALUE; Process=$env:QA_FIXTURE_PROCESS; Other=$env:QA_FIXTURE_NOT_SELECTED } | ConvertTo-Json -Compress
                """, new()
            {
                ["QA_FIRST"] = first, ["QA_SECOND"] = second,
                ["QA_ASSEMBLIES"] = TestContext.CurrentContext.TestDirectory,
                ["QA_FIXTURE_PROCESS"] = "process-value", ["QA_FIXTURE_VALUE"] = null, ["QA_FIXTURE_NOT_SELECTED"] = null
            });
            Assert.That(result.Exit, Is.Zero, result.Error);
            using var json = JsonDocument.Parse(result.Output);
            Assert.That(json.RootElement.GetProperty("Value").GetString(), Is.EqualTo("profile quoted value"));
            Assert.That(json.RootElement.GetProperty("Process").GetString(), Is.EqualTo("process-value"));
            Assert.That(json.RootElement.GetProperty("Other").ValueKind, Is.EqualTo(JsonValueKind.Null));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestCase("pull_request", "TestCategory=Unit", false)]
    [TestCase("push", "TestCategory=Unit|CaseId=AUTH-019", true)]
    public async Task AutomaticProfilesIgnoreLiveCliOverridesAsync(string eventName, string filter, bool browser)
    {
        var result = await RunAsync("& $env:QA_RUNNER -Target WordPress -Suite API -Environment PROD -PlanOnly; exit $LASTEXITCODE",
            RunnerEnvironment(eventName));
        Assert.That(result.Exit, Is.Zero, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        Assert.That(json.RootElement.GetProperty("Filter").GetString(), Is.EqualTo(filter));
        Assert.That(json.RootElement.GetProperty("NeedsBrowser").GetBoolean(), Is.EqualTo(browser));
        Assert.That(json.RootElement.GetProperty("RequiredSettings").GetArrayLength(), Is.Zero);
    }

    [Test]
    public async Task DemoQaManualPreflightMatchesReportedConfigurationAsync()
    {
        var result = await RunAsync("& $env:QA_RUNNER -Target DemoQA -Suite All -Environment STAGE -Browser chromium -Workers 1 -ValidateOnly -CheckCredentials; exit $LASTEXITCODE",
            RunnerEnvironment("workflow_dispatch"));
        Assert.That(result.Exit, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Contain("Validated: target=DemoQA"));
    }

    [Test]
    public async Task ApprovedFinmoreDemoPassesPolicyWithoutOperationsCheckboxAsync()
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["FINMORE_USER_EMAIL"] = "approved-profile@example.test";
        values["FINMORE_USER_PASSWORD"] = "synthetic-fixture-value";
        values["FINMORE_ABSENT_EMAIL"] = "absent@example.test";
        var result = await RunAsync("& $env:QA_RUNNER -Target Finmore -Suite All -Environment STAGE -ValidateOnly -CheckCredentials; exit $LASTEXITCODE", values);
        Assert.That(result.Exit, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Contain("Validated: target=Finmore"));
        Assert.That(result.Output, Does.Not.Contain("synthetic-fixture-value"));
    }

    [Test]
    public async Task MissingPremierStageUrlReportsConfigurationErrorInsteadOfUriOverloadFailureAsync()
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["PREMIER_STAGE_URL"] = null; values["BASE_URL"] = null;
        var result = await RunAsync("& $env:QA_RUNNER -Target Premier -Suite All -Environment STAGE -AllowOperations -ValidateOnly", values);
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Error, Does.Contain("Premier STAGE requires PREMIER_STAGE_URL"));
        Assert.That(result.Error, Does.Not.Contain("Cannot convert argument"));
    }

    [Test]
    public async Task MissingSelectedCredentialsFailAtEarlyManualPreflightAsync()
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["WP_USER"] = null; values["WP_APP_PASSWORD"] = null;
        var result = await RunAsync("& $env:QA_RUNNER -Target WordPress -Suite All -AllowOperations -ValidateOnly -CheckCredentials", values);
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Error, Does.Contain("Missing selected-suite settings: WP_USER, WP_APP_PASSWORD"));
    }

    private static Dictionary<string, string?> RunnerEnvironment(string eventName) => new()
    {
        ["QA_RUNNER"] = Path.Combine(TestConfig.FindProjectDirectory()!, "tools", "ci", "Invoke-Tests.ps1"),
        ["GITHUB_EVENT_NAME"] = eventName, ["GITHUB_REF_NAME"] = "main", ["DEFAULT_BRANCH"] = "main",
        ["GITHUB_OUTPUT"] = null, ["INPUT_ALLOW_OPERATIONS"] = "false", ["INPUT_ALLOW_PRODUCTION"] = "false"
    };

    private static Task<(int Exit, string Output, string Error)> PlanAsync(string target, string suite) =>
        RunAsync("Get-TestRunPlan -Target $env:QA_TARGET -Suite $env:QA_SUITE | ConvertTo-Json -Depth 4 -Compress", new() { ["QA_TARGET"] = target, ["QA_SUITE"] = suite });

    private static async Task<(int Exit, string Output, string Error)> RunAsync(string command, Dictionary<string, string?> values)
    {
        var options = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        options.ArgumentList.Add("-NoProfile"); options.ArgumentList.Add("-Command");
        options.ArgumentList.Add("$ErrorActionPreference='Stop'; Import-Module $env:QA_MODULE -Force; " + command);
        options.Environment["QA_MODULE"] = Module;
        foreach (var (key, value) in values)
        {
            if (value is null) options.Environment.Remove(key);
            else options.Environment[key] = value;
        }
        using var process = Process.Start(options)!;
        var output = process.StandardOutput.ReadToEndAsync(); var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, (await output).Trim(), (await error).Trim());
    }
}
