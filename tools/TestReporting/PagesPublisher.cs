using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TestReporting;

internal static class PagesPublisher
{
    private const string Branch = "gh-pages";
    private const int MaximumSize = 1_000_000;

    public static async Task PublishAsync(string path, Func<string, string?> env, HttpClient client,
        Func<TimeSpan, Task>? delay = null)
    {
        var token = env("TEST_REPORTS_PAGES_TOKEN");
        if (string.IsNullOrEmpty(token))
            throw new ReportingException("Missing TEST_REPORTS_PAGES_TOKEN.");
        var (api, relativePath) = Target(env);
        var output = env("GITHUB_OUTPUT") ?? throw new ReportingException("GITHUB_OUTPUT is missing.");
        using var file = File.OpenRead(path);
        if (file.Length > MaximumSize)
            throw new ReportingException("The HTML artifact exceeds 1 MB.");
        var content = new byte[(int)file.Length];
        await file.ReadExactlyAsync(content);
        if (!content.AsSpan().StartsWith("<!doctype html>"u8))
            throw new ReportingException("The HTML artifact is invalid.");

        delay ??= duration => Task.Delay(duration);
        try
        {
            var site = await PagesBaseAsync(client, api, token);
            var url = $"{site}/{relativePath[..^"index.html".Length]}";
            await StoreAsync(client, api, relativePath, content, token, delay);
            await VerifyAsync(client, url, content, delay);
            File.AppendAllText(output, $"url={url}\n");
            Console.WriteLine("The published HTML report was verified over HTTPS.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or
                                          InvalidOperationException or KeyNotFoundException)
        {
            throw new ReportingException("Report publication failed. Check the Pages configuration, token access and connectivity.");
        }
    }

    public static (string Api, string RelativePath) Target(Func<string, string?> env)
    {
        var target = env("TEST_REPORTS_REPOSITORY") ?? "";
        if (!ReportLinks.IsRepository(target) || target.Equals(env("GITHUB_REPOSITORY"), StringComparison.OrdinalIgnoreCase))
            throw new ReportingException("TEST_REPORTS_REPOSITORY must name a separate repository in owner/name format.");
        string[] identity = [env("GITHUB_REPOSITORY_ID") ?? "", env("GITHUB_RUN_ID") ?? "", env("REPORT_ATTEMPT") ?? ""];
        if (!identity.All(ReportLinks.IsId))
            throw new ReportingException("Missing or invalid repository, run or attempt ID.");
        return ($"https://api.github.com/repos/{target}", $"runs/{string.Join('/', identity)}/index.html");
    }

    private static async Task<string> PagesBaseAsync(HttpClient client, string api, string token)
    {
        using var response = await RequestAsync(client, $"{api}/pages", token);
        if (!response.IsSuccessStatusCode)
            throw new ReportingException($"Cannot read Pages settings (HTTP {(int)response.StatusCode}). Check the site and token access.");
        using var settings = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
        var site = settings.RootElement;
        if (!site.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object ||
            !site.TryGetProperty("public", out var visibility) || visibility.ValueKind != JsonValueKind.True ||
            source.GetProperty("branch").GetString() != Branch || source.GetProperty("path").GetString() != "/")
            throw new ReportingException("Configure a public Pages site that deploys from the root of gh-pages.");
        if (site.TryGetProperty("build_type", out var type) && type.GetString() == "workflow")
            throw new ReportingException("Configure Pages to deploy from a branch.");
        return ReportLinks.Https(site.GetProperty("html_url").GetString())?.TrimEnd('/') ??
               throw new ReportingException("Pages has no usable HTTPS URL.");
    }

    private static async Task StoreAsync(HttpClient client, string api, string path, byte[] bytes, string token, Func<TimeSpan, Task> delay)
    {
        var endpoint = $"{api}/contents/{path}";
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                // Omitting sha makes writes create-only. Conflicts can verify an identical file.
                using var response = await RequestAsync(client, endpoint, token, data: new
                {
                    branch = Branch,
                    message = $"Publish test report {path}",
                    content = Convert.ToBase64String(bytes)
                });
                if (response.IsSuccessStatusCode)
                    return;
                if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
                {
                    using var saved = await RequestAsync(client, $"{endpoint}?ref={Branch}", token, "application/vnd.github.raw+json");
                    if (saved.IsSuccessStatusCode)
                    {
                        if ((await saved.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(bytes))
                            return;
                        throw new ReportingException("Another report already occupies this run and attempt path.");
                    }
                    if (saved.StatusCode != HttpStatusCode.NotFound && !Retryable(saved.StatusCode))
                        throw new ReportingException($"Cannot check existing report (HTTP {(int)saved.StatusCode}).");
                }
                else if (!Retryable(response.StatusCode))
                    throw new ReportingException($"Pages repository rejected the upload (HTTP {(int)response.StatusCode}).");
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                // The server may have committed before the connection failed. The next request verifies a collision.
            }
            if (attempt < 4)
                await delay(TimeSpan.FromSeconds(1 << attempt));
        }
        throw new ReportingException("Unable to save the report to the Pages source branch after retries.");
    }

    private static async Task VerifyAsync(HttpClient client, string url, byte[] content, Func<TimeSpan, Task> delay)
    {
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromMinutes(10))
        {
            try
            {
                using var response = await RequestAsync(client, url, accept: "text/html");
                if (response.IsSuccessStatusCode)
                {
                    if (response.Content.Headers.ContentType?.MediaType?.Equals("text/html", StringComparison.OrdinalIgnoreCase) == true &&
                        (await response.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual(content))
                        return;
                }
                else if (response.StatusCode != HttpStatusCode.NotFound && !Retryable(response.StatusCode))
                    throw new ReportingException($"Published page could not be opened (HTTP {(int)response.StatusCode}).");
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                // Retry while Pages deploys or the network recovers.
            }
            await delay(TimeSpan.FromSeconds(10));
        }
        throw new ReportingException("Upload completed, but Pages did not serve the matching report before the verification deadline.");
    }

    private static bool Retryable(HttpStatusCode status) =>
        status is HttpStatusCode.TooManyRequests or HttpStatusCode.InternalServerError or HttpStatusCode.BadGateway or
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    private static async Task<HttpResponseMessage> RequestAsync(HttpClient client, string url, string? token = null,
        string accept = "application/vnd.github+json", object? data = null)
    {
        using var request = new HttpRequestMessage(data is null ? HttpMethod.Get : HttpMethod.Put, url);
        request.Headers.Accept.ParseAdd(accept);
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        request.Headers.UserAgent.ParseAdd("test-report");
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (data is not null)
            request.Content = JsonContent.Create(data);
        return await client.SendAsync(request);
    }
}
