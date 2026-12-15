using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using NUnit.Framework;

namespace TestReporting.Tests;

public sealed class DeliveryTests
{
    private const string Site = "https://example.test/site";
    private const string Page = Site + "/runs/123/456/2/";
    private const string Html = "<!doctype html><title>Sample</title>";
    private string root = null!;
    private Dictionary<string, string?> env = null!;

    [SetUp]
    public void SetUp()
    {
        root = Directory.CreateTempSubdirectory("deliver-report-").FullName;
        env = new()
        {
            ["GITHUB_REPOSITORY"] = "owner/tests", ["GITHUB_REPOSITORY_ID"] = "123", ["GITHUB_RUN_ID"] = "456",
            ["GITHUB_EVENT_NAME"] = "pull_request", ["GITHUB_HEAD_REF"] = "feature/[example]&<text>",
            ["TEST_REPORTS_REPOSITORY"] = "owner/site", ["REPORT_ATTEMPT"] = "2", ["TEST_REPORTS_PAGES_TOKEN"] = "fake",
            ["GITHUB_OUTPUT"] = Path.Combine(root, "output")
        };
    }

    [TearDown]
    public void CleanDirectory() => Directory.Delete(root, recursive: true);

    [Test]
    public void AddsVerifiedReportAndRunButtons()
    {
        env["WEB_REPORT_URL"] = Page;
        env["PUBLICATION_RESULT"] = "success";
        var message = TelegramFormat.Build(Notification(new(9, 1, 0, 0, 0, 0, 10)), env.GetValueOrDefault);
        Assert.That(message.Text, Does.Contain("<code>feature/[example]&amp;&lt;text&gt;</code>").And.Contain("🔴 FAILED"));
        Assert.That(message.Keyboard!.Rows[0].Select(button => button.Url), Is.EqualTo(new[] { Page, Page + "?status=failures#results-title" }));
        Assert.That(message.Keyboard.Rows[1][0].Url, Is.EqualTo("https://github.com/owner/tests/actions/runs/456"));
    }

    [TestCase("failure")]
    [TestCase("skipped")]
    public void FallsBackToArtifactAndRunWhenPublicationIsUnavailable(string state)
    {
        env["PUBLICATION_RESULT"] = state;
        env["WEB_REPORT_URL"] = Page;
        env["WEB_ARTIFACT_URL"] = "https://github.com/owner/tests/actions/runs/456/artifacts/78";
        var message = TelegramFormat.Build(null, env.GetValueOrDefault);
        Assert.That(message.Text, Does.Contain("Проблема запуску"));
        Assert.That(message.Keyboard!.Rows[0][0], Is.EqualTo(new TelegramButton("📥 Download Report", env["WEB_ARTIFACT_URL"]!)));
        Assert.That(message.Keyboard.Rows.SelectMany(row => row).Select(button => button.Url), Does.Not.Contain(Page));
    }

    [Test]
    public void RejectsUnsafeLinksAndKeepsRunButton()
    {
        env["PUBLICATION_RESULT"] = "success";
        env["WEB_REPORT_URL"] = "https://user:secret@example.test/";
        env["WEB_ARTIFACT_URL"] = "javascript:alert(1)";
        var message = TelegramFormat.Build(null, env.GetValueOrDefault);
        Assert.That(message.Keyboard!.Rows.Length, Is.EqualTo(1));
        Assert.That(message.Keyboard.Rows[0][0].Url, Is.EqualTo("https://github.com/owner/tests/actions/runs/456"));
    }

    [Test]
    public async Task SendsOneHtmlRequestWithKeyboard()
    {
        var calls = 0;
        env["TELEGRAM_BOT_TOKEN"] = "1234567:example";
        env["TELEGRAM_CHAT_ID"] = "42";
        env["TELEGRAM_SUMMARY_PATH"] = Path.Combine(root, "summary");
        File.WriteAllText(env["TELEGRAM_SUMMARY_PATH"]!, JsonSerializer.Serialize(Notification(new(10, 0, 0, 0, 0, 0, 10))));
        using var client = new HttpClient(new Stub(async request =>
        {
            calls++;
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(request.RequestUri?.AbsolutePath, Is.EqualTo("/bot1234567:example/sendMessage"));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.That(body.RootElement.GetProperty("chat_id").GetString(), Is.EqualTo("42"));
            Assert.That(body.RootElement.GetProperty("text").GetString(), Does.Contain("<b>100% SUCCESS RATE</b>"));
            Assert.That(body.RootElement.GetProperty("parse_mode").GetString(), Is.EqualTo("HTML"));
            Assert.That(body.RootElement.GetProperty("reply_markup").GetProperty("inline_keyboard")[0][0].GetProperty("text").GetString(),
                Is.EqualTo("🔗 GitHub Actions"));
            return Response(HttpStatusCode.OK, """{"ok":true}""");
        }));
        await Telegram.SendAsync(env.GetValueOrDefault, client);
        Assert.That(calls, Is.EqualTo(1));
    }

    [TestCase(HttpStatusCode.TooManyRequests, "{}")]
    [TestCase(HttpStatusCode.OK, """{"ok":false}""")]
    public void TelegramFailureIsReportedWithoutRetryOrExposingSecrets(HttpStatusCode status, string response)
    {
        var count = 0;
        env["TELEGRAM_BOT_TOKEN"] = "1234567:example";
        env["TELEGRAM_CHAT_ID"] = "42";
        env["TELEGRAM_SUMMARY_PATH"] = Path.Combine(root, "missing");
        using var client = new HttpClient(new Stub(_ =>
        {
            count++;
            return Task.FromResult(Response(status, response));
        }));
        var exception = Assert.ThrowsAsync<ReportingException>(() => Telegram.SendAsync(env.GetValueOrDefault, client));
        Assert.That(exception!.Message, Does.Contain("Telegram").And.Not.Contain("1234567:example"));
        Assert.That(count, Is.EqualTo(1));
    }

    [TestCase("TELEGRAM_BOT_TOKEN")]
    [TestCase("TELEGRAM_CHAT_ID")]
    public void RequiresBothSecretsForDelivery(string missing)
    {
        env["TELEGRAM_BOT_TOKEN"] = "fake-token";
        env["TELEGRAM_CHAT_ID"] = "42";
        env.Remove(missing);
        using var client = new HttpClient(new Stub(_ => throw new AssertionException("Unexpected HTTP request.")));
        var exception = Assert.ThrowsAsync<ReportingException>(() => Telegram.SendAsync(env.GetValueOrDefault, client));
        Assert.That(exception!.Message, Does.Contain("secrets are missing"));
    }

    [TestCase(null)]
    [TestCase("{")]
    [TestCase("{\"Statistics\":{},\"Incomplete\":false}")]
    public async Task MissingOrCorruptSummaryStillPreviewsInfrastructureError(string? content)
    {
        var path = Path.Combine(root, "summary");
        env["TELEGRAM_SUMMARY_PATH"] = path;
        if (content is not null)
            File.WriteAllText(path, content);
        using var preview = JsonDocument.Parse(await Telegram.PreviewAsync(key =>
            key.StartsWith("TELEGRAM_", StringComparison.Ordinal) && key != "TELEGRAM_SUMMARY_PATH"
                ? throw new AssertionException("Preview read a secret.") : env.GetValueOrDefault(key)));
        Assert.That(preview.RootElement.GetProperty("text").GetString(), Does.Contain("🟠 BROKEN").And.Not.Contain("Total tests"));
        Assert.That(preview.RootElement.TryGetProperty("chat_id", out _), Is.False);
    }

    [Test]
    public void PagesPathUsesTestAttemptAndSeparateRepository()
    {
        Assert.That(PagesPublisher.Target(env.GetValueOrDefault), Is.EqualTo(("https://api.github.com/repos/owner/site", "runs/123/456/2/index.html")));
        env["REPORT_ATTEMPT"] = "3";
        Assert.That(PagesPublisher.Target(env.GetValueOrDefault).RelativePath, Is.EqualTo("runs/123/456/3/index.html"));
        env["TEST_REPORTS_REPOSITORY"] = "OWNER/TESTS";
        Assert.Throws<ReportingException>(() => PagesPublisher.Target(env.GetValueOrDefault));
    }

    [Test]
    public async Task RetriesConflictingCreateAndConfirmsExactHtmlWithoutCredentials()
    {
        int writes = 0, reads = 0, siteRequests = 0;
        using var client = new HttpClient(new Stub(async request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/pages"))
                return SiteSettings();
            if (uri.Host == "example.test")
            {
                Assert.That(request.Headers.Authorization, Is.Null);
                siteRequests++;
                return siteRequests == 1 ? Response(HttpStatusCode.OK, "earlier page", "text/html") : Response(HttpStatusCode.OK, Html, "text/html");
            }
            if (request.Method == HttpMethod.Put)
            {
                writes++;
                using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                Assert.That(body.RootElement.TryGetProperty("sha", out _), Is.False);
                Assert.That(body.RootElement.GetProperty("branch").GetString(), Is.EqualTo("gh-pages"));
                return Response(writes == 1 ? HttpStatusCode.Conflict : HttpStatusCode.Created);
            }
            reads++;
            Assert.That(uri.Query, Is.EqualTo("?ref=gh-pages"));
            return Response(HttpStatusCode.NotFound);
        }));
        await PagesPublisher.PublishAsync(WriteHtml(), env.GetValueOrDefault, client, _ => Task.CompletedTask);
        Assert.That((writes, reads, siteRequests), Is.EqualTo((2, 1, 2)));
        Assert.That(File.ReadAllText(env["GITHUB_OUTPUT"]!), Is.EqualTo($"url={Page}\n"));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ExistingPageIsIdempotentOnlyForIdenticalBytes(bool identical)
    {
        using var client = new HttpClient(new Stub(request => Task.FromResult(
            request.RequestUri!.Host == "example.test" ? Response(HttpStatusCode.OK, Html, "text/html") :
            request.RequestUri.AbsolutePath.EndsWith("/pages") ? SiteSettings() :
            request.Method == HttpMethod.Put ? Response(HttpStatusCode.UnprocessableEntity) :
            Response(HttpStatusCode.OK, identical ? Html : "different"))));
        var path = WriteHtml();
        if (identical)
            await PagesPublisher.PublishAsync(path, env.GetValueOrDefault, client);
        else
            Assert.ThrowsAsync<ReportingException>(() => PagesPublisher.PublishAsync(path, env.GetValueOrDefault, client));
        Assert.That(File.Exists(env["GITHUB_OUTPUT"]!), Is.EqualTo(identical));
    }

    [TestCase(false, HttpStatusCode.OK)]
    [TestCase(true, HttpStatusCode.Forbidden)]
    public void NeverExposesUrlWhenSettingsOrVerificationFail(bool publiclyAccessible, HttpStatusCode siteStatus)
    {
        using var client = new HttpClient(new Stub(request => Task.FromResult(
            request.RequestUri!.Host == "example.test" ? Response(siteStatus) :
            request.RequestUri.AbsolutePath.EndsWith("/pages") ? SiteSettings(publiclyAccessible) : Response(HttpStatusCode.Created))));
        var path = WriteHtml();
        Assert.ThrowsAsync<ReportingException>(() => PagesPublisher.PublishAsync(path, env.GetValueOrDefault, client));
        Assert.That(File.Exists(env["GITHUB_OUTPUT"]!), Is.False);
    }

    [Test]
    public async Task ReadsPriorRunBaselineFromLatestMatchingAttempt()
    {
        env["GH_TOKEN"] = "fake";
        env["GITHUB_WORKFLOW"] = "Tests";
        var branch = JsonSerializer.Serialize(env["GITHUB_HEAD_REF"]);
        using var zipBytes = new MemoryStream();
        using (var archive = new ZipArchive(zipBytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("baseline.json").Open());
            writer.Write("""{"signature":"match","pass_rate":75.0,"passed":3,"failed":1,"duration_seconds":50,"browser":"chromium"}""");
        }
        var downloads = new List<string>();
        using var client = new HttpClient(new Stub(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var response = path.EndsWith("/runs") ? Response(HttpStatusCode.OK, $$"""
                {"workflow_runs":[{"id":125,"event":"pull_request","head_branch":{{branch}},"status":"completed","name":"Tests"}]}
                """) : path.EndsWith("/artifacts") ? Response(HttpStatusCode.OK, """
                {"artifacts":[{"id":10,"name":"test-results","expired":false},{"id":11,"name":"test-results-2","expired":false}]}
                """) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zipBytes.ToArray()) };
            if (path.EndsWith("/zip"))
                downloads.Add(path);
            return Task.FromResult(response);
        }));
        var baseline = await Baseline.FindAsync(client, env.GetValueOrDefault, "match", "chromium");
        Assert.That(baseline, Is.EqualTo(new RunBaseline("match", 75, 3, 1, 50, "chromium")));
        Assert.That(downloads.Single(), Does.EndWith("/11/zip"));
        Assert.That(await Baseline.FindAsync(client, env.GetValueOrDefault, "match", "firefox"), Is.Null);
    }

    private string WriteHtml()
    {
        var path = Path.Combine(root, "index.html");
        File.WriteAllText(path, Html);
        return path;
    }

    private static RunNotification Notification(RunStatistics stats) =>
        new(stats, false, null, null, "chromium", "Ubuntu", ["premier"], [], [], null);

    private static HttpResponseMessage SiteSettings(bool publiclyAccessible = true) => Response(HttpStatusCode.OK, JsonSerializer.Serialize(new
    {
        @public = publiclyAccessible, source = new { branch = "gh-pages", path = "/" }, build_type = "legacy", html_url = Site + "/"
    }));

    private static HttpResponseMessage Response(HttpStatusCode status, string body = "", string type = "application/json")
    {
        var result = new HttpResponseMessage(status) { Content = new StringContent(body) };
        result.Content.Headers.ContentType = new MediaTypeHeaderValue(type);
        return result;
    }

    private sealed class Stub(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => responder(request);
    }
}
