using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TestReporting;

internal static class Baseline
{
    public static async Task<RunBaseline?> FindAsync(HttpClient client, Func<string, string?> env, string signature, string? browser)
    {
        var repo = env("GITHUB_REPOSITORY") ?? "";
        var run = env("GITHUB_RUN_ID") ?? "";
        var branch = ReportLinks.Branch(env);
        var trigger = env("GITHUB_EVENT_NAME");
        var workflow = env("GITHUB_WORKFLOW");
        var token = env("GH_TOKEN");
        var server = ReportLinks.Https(env("GITHUB_API_URL") ?? "https://api.github.com");
        if (server is null || !ReportLinks.IsRepository(repo) || !ReportLinks.IsId(run) ||
            string.IsNullOrEmpty(branch) || string.IsNullOrEmpty(trigger) || string.IsNullOrEmpty(workflow) || string.IsNullOrEmpty(token))
            return null;

        var api = $"{server.TrimEnd('/')}/repos/{repo}/actions";
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var cancellation = deadline.Token;
        try
        {
            using var json = JsonDocument.Parse(await GetAsync(client, $"{api}/runs?per_page=100", token, cancellation));
            foreach (var item in json.RootElement.GetProperty("workflow_runs").EnumerateArray())
            {
                var id = item.GetProperty("id").GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (id == run || item.GetProperty("event").GetString() != trigger || item.GetProperty("head_branch").GetString() != branch ||
                    item.GetProperty("status").GetString() != "completed" || item.GetProperty("name").GetString() != workflow)
                    continue;

                using var artifacts = JsonDocument.Parse(await GetAsync(client, $"{api}/runs/{id}/artifacts", token, cancellation));
                var candidates = new List<(int Attempt, long Id)>();
                foreach (var artifact in artifacts.RootElement.GetProperty("artifacts").EnumerateArray())
                {
                    var match = Regex.Match(artifact.GetProperty("name").GetString() ?? "", @"\Atest-results(?:-([0-9]+))?\z");
                    if (match.Success && !artifact.GetProperty("expired").GetBoolean())
                        candidates.Add((int.TryParse(match.Groups[1].Value, out var attempt) ? attempt : 1, artifact.GetProperty("id").GetInt64()));
                }
                foreach (var candidate in candidates.OrderByDescending(candidate => candidate.Attempt))
                {
                    try
                    {
                        using var archive = new ZipArchive(new MemoryStream(await GetAsync(client, $"{api}/artifacts/{candidate.Id}/zip", token, cancellation)));
                        var entry = archive.Entries.FirstOrDefault(entry => entry.Name == "baseline.json");
                        if (entry is null || entry.Length > 65_536)
                            continue;
                        using var stream = entry.Open();
                        using var baseline = await JsonDocument.ParseAsync(stream, cancellationToken: cancellation);
                        var record = baseline.RootElement;
                        if (record.TryGetProperty("browser", out var recordedBrowser) &&
                            !string.Equals(recordedBrowser.GetString(), browser, StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (record.TryGetProperty("signature", out var key) && key.GetString() == signature &&
                            record.TryGetProperty("pass_rate", out var rate) && rate.TryGetDouble(out var value) && value is >= 0 and <= 100)
                            return record.Deserialize<RunBaseline>();
                    }
                    catch (Exception exception) when (exception is HttpRequestException or InvalidDataException or JsonException or InvalidOperationException)
                    {
                        // An expired or invalid baseline does not invalidate this run.
                    }
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or
                                          JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
        return null;
    }

    private static async Task<byte[]> GetAsync(HttpClient client, string url, string token, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("test-report");
        // HttpClient drops Authorization on redirects to the signed Actions artifact download.
        using var response = await client.SendAsync(request, cancellation);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }
}
