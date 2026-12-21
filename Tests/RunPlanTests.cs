using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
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
        var result = await RunAsync("& $env:QA_RUNNER -Profile WordPress-All -Browser webkit -Workers 4 -PlanOnly; exit $LASTEXITCODE",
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
        var result = await RunAsync("& $env:QA_RUNNER -Profile DemoQA-All -Browser chromium -Workers 1 -ValidateOnly -CheckCredentials; exit $LASTEXITCODE",
            RunnerEnvironment("workflow_dispatch"));
        Assert.That(result.Exit, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Contain("Validated: profile=DemoQA-All target=DemoQA"));
    }

    [Test]
    public async Task ApprovedFinmoreDemoPassesPolicyWithoutOperationsCheckboxAsync()
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["FINMORE_USER_EMAIL"] = "approved-profile@example.test";
        values["FINMORE_USER_PASSWORD"] = "synthetic-fixture-value";
        values["FINMORE_ABSENT_EMAIL"] = "absent@example.test";
        var result = await RunAsync("& $env:QA_RUNNER -Profile Finmore-All -ValidateOnly -CheckCredentials; exit $LASTEXITCODE", values);
        Assert.That(result.Exit, Is.Zero, result.Error);
        Assert.That(result.Output, Does.Contain("Validated: profile=Finmore-All target=Finmore"));
        Assert.That(result.Output, Does.Not.Contain("synthetic-fixture-value"));
    }

    [TestCase("All"), TestCase("Premier-STAGE"), TestCase("Premier-PROD"), TestCase("WordPress-UI"), TestCase("Invented")]
    public async Task UnavailableProfilesFailBeforeExecutionAsync(string profile)
    {
        var values = RunnerEnvironment("workflow_dispatch"); values["QA_PROFILE"] = profile;
        var result = await RunAsync("& $env:QA_RUNNER -Profile $env:QA_PROFILE -PlanOnly", values);
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Output, Is.Empty);
        Assert.That(result.Error, Does.Contain("Unknown or unavailable run profile"));
    }

    [Test]
    public async Task MissingSelectedCredentialsFailAtEarlyManualPreflightAsync()
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["WP_USER"] = null; values["WP_APP_PASSWORD"] = null;
        var result = await RunAsync("& $env:QA_RUNNER -Profile WordPress-All -ValidateOnly -CheckCredentials", values);
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Error, Does.Contain("Missing selected-suite settings: WP_USER, WP_APP_PASSWORD"));
    }

    [TestCase("Unit", "All", "Unit", "TestCategory=Unit", false, "")]
    [TestCase("WordPress-All", "WordPress", "All", "TestCategory=WordPress", false, "WP_USER,WP_APP_PASSWORD")]
    [TestCase("DemoQA-All", "DemoQA", "All", "TestCategory=DemoQA", true, "")]
    [TestCase("Finmore-All", "Finmore", "All", "TestCategory=Finmore", true, "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD,FINMORE_ABSENT_EMAIL")]
    [TestCase("Finmore-Smoke", "Finmore", "Smoke", "TestCategory=Finmore&TestCategory=Smoke", true, "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD")]
    [TestCase("Finmore-UI", "Finmore", "UI", "TestCategory=Finmore&TestCategory=UI", true, "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD,FINMORE_ABSENT_EMAIL")]
    [TestCase("Finmore-E2E", "Finmore", "E2E", "TestCategory=Finmore&TestCategory=E2E", true, "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD")]
    public async Task ReadyProfileResolvesExactScopeAndOnlyItsCredentialsAsync(string profile, string target,
        string suite, string filter, bool browser, string keys)
    {
        var result = await RunAsync("Get-TestProfile -Profile $env:QA_PROFILE | ConvertTo-Json -Depth 4 -Compress", new() { ["QA_PROFILE"] = profile });
        Assert.That(result.Exit, Is.Zero, result.Error);
        using var json = JsonDocument.Parse(result.Output);
        var plan = json.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(plan.GetProperty("Profile").GetString(), Is.EqualTo(profile));
            Assert.That(plan.GetProperty("Target").GetString(), Is.EqualTo(target));
            Assert.That(plan.GetProperty("Suite").GetString(), Is.EqualTo(suite));
            Assert.That(plan.GetProperty("Filter").GetString(), Is.EqualTo(filter));
            Assert.That(plan.GetProperty("NeedsBrowser").GetBoolean(), Is.EqualTo(browser));
            Assert.That(plan.GetProperty("NeedsPremier").GetBoolean(), Is.False);
            Assert.That(plan.GetProperty("GitHubEnvironment").GetString(), Is.EqualTo(profile == "Unit" ? "CI" : "STAGE"));
            Assert.That(plan.GetProperty("RequiredSettings").EnumerateArray().Select(x => x.GetString()),
                Is.EqualTo(keys.Length == 0 ? [] : keys.Split(',')));
        });
    }

    [Test]
    public void WorkflowOffersExactlyTheProfilesFromTheCatalog()
    {
        var root = TestConfig.FindProjectDirectory()!;
        using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Config", "run-profiles.json")));
        var workflow = File.ReadAllText(Path.Combine(root, ".github", "workflows", "tests.yml"));
        var input = workflow[..workflow.IndexOf("permissions:", StringComparison.Ordinal)];
        var options = Regex.Match(input, @"(?s)profile:\s*\n.*?options:\s*\[([^\]]+)\]");
        Assert.That(options.Success, Is.True);
        Assert.That(options.Groups[1].Value.Split(',').Select(x => x.Trim()),
            Is.EqualTo(catalog.RootElement.EnumerateObject().Select(x => x.Name)));
        Assert.That(Regex.IsMatch(input, @"^      (target|suite|environment|allow_operations|allow_production):", RegexOptions.Multiline), Is.False);
    }

    [Test]
    public async Task LegacyRunnerParametersCannotSilentlyFallBackToUnitAsync()
    {
        var result = await RunAsync("& $env:QA_RUNNER -Target WordPress -PlanOnly", RunnerEnvironment("workflow_dispatch"));
        Assert.That(result.Exit, Is.Not.Zero);
        Assert.That(result.Output, Is.Empty);
        Assert.That(result.Error, Does.Contain("Target"));
    }

    [TestCase("WordPress-All", 200, true)]
    [TestCase("WordPress-All", 503, false)]
    [TestCase("Unit", 0, true)]
    public async Task ConnectivityPreflightIsPublicAndSkipsUnitAsync(string profile, int status, bool succeeds)
    {
        var values = RunnerEnvironment("workflow_dispatch");
        values["QA_PROFILE"] = profile; values["QA_STATUS"] = status.ToString();
        var result = await RunAsync("""
            function global:Invoke-WebRequest {
                [CmdletBinding()] param([string]$Uri, [string]$Method, [int]$TimeoutSec, [int]$MaximumRedirection, [switch]$SkipHttpErrorCheck)
                if ($env:QA_PROFILE -eq 'Unit') { throw 'Unit must not make HTTP requests.' }
                if ($Method -ne 'Get' -or $MaximumRedirection -ne 0 -or $Uri -ne 'https://dev.emeli.in.ua/wp-json/wp/v2/') { throw 'Unexpected HTTP request.' }
                @{StatusCode=[int]$env:QA_STATUS}
            }
            & $env:QA_RUNNER -Profile $env:QA_PROFILE -ValidateOnly -CheckConnectivity
            exit $LASTEXITCODE
            """, values);
        Assert.That(result.Exit == 0, Is.EqualTo(succeeds), result.Error);
        if (!succeeds) Assert.That(result.Error, Does.Contain("Connectivity failed for profile=WordPress-All"));
    }

    [TestCase("WordPress-All", "WP_USER,WP_APP_PASSWORD")]
    [TestCase("Finmore-All", "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD,FINMORE_ABSENT_EMAIL")]
    [TestCase("Finmore-Smoke", "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD")]
    [TestCase("Finmore-UI", "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD,FINMORE_ABSENT_EMAIL")]
    [TestCase("Finmore-E2E", "FINMORE_USER_EMAIL,FINMORE_USER_PASSWORD")]
    public async Task MissingSettingsPersistOnlySafeNamesForEveryCredentialProfileAsync(string profile, string expected)
    {
        var root = Directory.CreateTempSubdirectory("preflight-status-").FullName;
        try
        {
            var path = Path.Combine(root, "status.json");
            var values = RunnerEnvironment("workflow_dispatch");
            values["QA_PROFILE"] = profile; values["PREFLIGHT_STATUS_PATH"] = path;
            foreach (var key in new[] { "WP_USER", "WP_APP_PASSWORD", "FINMORE_USER_EMAIL", "FINMORE_USER_PASSWORD", "FINMORE_ABSENT_EMAIL" }) values[key] = null;
            var result = await RunAsync("& $env:QA_RUNNER -Profile $env:QA_PROFILE -ValidateOnly -CheckCredentials", values);
            Assert.That(result.Exit, Is.Not.Zero);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(path));
            Assert.That(json.RootElement.GetProperty("stage").GetString(), Is.EqualTo("credentials"));
            Assert.That(json.RootElement.GetProperty("missingSettings").EnumerateArray().Select(x => x.GetString()), Is.EqualTo(expected.Split(',')));
        }
        finally { Directory.Delete(root, true); }
    }

    [TestCase("configuration"), TestCase("credentials"), TestCase("connectivity")]
    [TestCase("sdk"), TestCase("build"), TestCase("browser"), TestCase("report")]
    public async Task BlockedReportNeedsNoSdkOrTrxAndNeverInventsTestResultsAsync(string stage)
    {
        var root = Directory.CreateTempSubdirectory("blocked-report-").FullName;
        try
        {
            var status = Path.Combine(root, "preflight.json");
            await File.WriteAllTextAsync(status, JsonSerializer.Serialize(new
            {
                stage, missingSettings = stage == "credentials"
                    ? new[] { "FINMORE_USER_EMAIL", "FINMORE_USER_PASSWORD", "synthetic-private-value" }
                    : new[] { "synthetic-private-value" }
            }));
            var values = new Dictionary<string, string?>
            {
                ["QA_WRITER"] = Path.Combine(TestConfig.FindProjectDirectory()!, "tools", "ci", "Write-BlockedReport.ps1"),
                ["QA_OUTPUT"] = root, ["PREFLIGHT_STATUS_PATH"] = status, ["GITHUB_OUTPUT"] = null, ["GITHUB_STEP_SUMMARY"] = null,
                ["TEST_PROFILE"] = "Finmore-Smoke", ["TEST_RUN_STARTED_AT"] = null,
                ["CREDENTIALS_OUTCOME"] = stage is "configuration" or "credentials" or "connectivity" ? "failure" : "skipped",
                ["SDK_OUTCOME"] = stage == "sdk" ? "failure" : "skipped",
                ["BUILD_OUTCOME"] = stage == "build" ? "failure" : "skipped",
                ["BROWSER_OUTCOME"] = stage == "browser" ? "failure" : "skipped",
                ["SUITE_OUTCOME"] = stage == "report" ? "failure" : "skipped",
                ["REPORTER_OUTCOME"] = "skipped"
            };
            var result = await RunAsync("& $env:QA_WRITER -OutputDirectory $env:QA_OUTPUT", values);
            Assert.That(result.Exit, Is.Zero, result.Error);
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "telegram-summary.json")));
            Assert.That(json.RootElement.GetProperty("Incomplete").GetBoolean(), Is.True);
            Assert.That(json.RootElement.GetProperty("Statistics").GetProperty("Total").GetInt32(), Is.Zero);
            Assert.That(json.RootElement.GetProperty("Failures").GetArrayLength(), Is.Zero);
            var html = await File.ReadAllTextAsync(Path.Combine(root, "index.html"));
            Assert.That(html, Does.Contain("Finmore-Smoke").And.Not.Contain("synthetic-private-value").And.Not.Contain("$script_hash"));
            Assert.That(html, Does.Contain(stage == "report" ? "Достовірні результати недоступні" : "Тести не запускалися"));
            Assert.That(html, Does.Not.Contain("class=\"test\""));
            Assert.That(File.Exists(Path.Combine(root, "report.md")), Is.True);
            Assert.That(File.Exists(Path.Combine(root, "diagnostics.log")), Is.True);
        }
        finally { Directory.Delete(root, true); }
    }

    private static Dictionary<string, string?> RunnerEnvironment(string eventName) => new()
    {
        ["QA_RUNNER"] = Path.Combine(TestConfig.FindProjectDirectory()!, "tools", "ci", "Invoke-Tests.ps1"),
        ["GITHUB_EVENT_NAME"] = eventName, ["GITHUB_REF_NAME"] = "main", ["DEFAULT_BRANCH"] = "main",
        ["GITHUB_OUTPUT"] = null, ["PREFLIGHT_STATUS_PATH"] = null, ["INPUT_PROFILE"] = null, ["INPUT_BROWSER"] = "chromium", ["INPUT_WORKERS"] = "1"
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
