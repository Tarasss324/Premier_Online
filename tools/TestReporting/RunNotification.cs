using System.Globalization;
using System.Text.Json.Serialization;

namespace TestReporting;

internal sealed record RunStatistics(
    [property: JsonRequired] int Passed, [property: JsonRequired] int Failed, [property: JsonRequired] int Skipped,
    [property: JsonRequired] int Broken, [property: JsonRequired] int NotExecuted, [property: JsonRequired] int Other,
    [property: JsonRequired] int Total)
{
    [JsonIgnore]
    public bool IsValid => Passed >= 0 && Failed >= 0 && Skipped >= 0 && Broken >= 0 && NotExecuted >= 0 && Other >= 0 &&
                           (long)Passed + Failed + Skipped + Broken + NotExecuted + Other == Total;

    [JsonIgnore]
    public double PassRate => Total > 0 ? 100.0 * Passed / Total : 0;

    public static RunStatistics From(Totals totals) => new(totals.Passed, totals.Failed, totals.Skipped - totals.NotExecuted,
        totals.Broken, totals.NotExecuted, totals.Other + totals.Unknown, totals.Total);
}

internal sealed record RunBaseline(
    [property: JsonPropertyName("signature")] string Signature,
    [property: JsonPropertyName("pass_rate")] double PassRate,
    [property: JsonPropertyName("passed")] int? Passed,
    [property: JsonPropertyName("failed")] int? Failed,
    [property: JsonPropertyName("duration_seconds")] double? Duration,
    [property: JsonPropertyName("browser")] string? Browser);

internal sealed record ProblemTest(string Name, string Reason);

internal sealed record RunNotification([property: JsonRequired] RunStatistics Statistics, [property: JsonRequired] bool Incomplete,
    DateTimeOffset? Start, double? Duration,
    string? Browser, string? Runner, string[] Groups, ProblemTest[] Failures, ProblemTest[] Broken, RunBaseline? Previous, string[]? TestTypes = null)
{
    public const string FileName = "telegram-summary.json";

    public static DateTimeOffset? Timestamp(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;

    public static string? BrowserFor(IEnumerable<string> groups, Func<string, string?> env) =>
        groups.Any(group => group is "premier" or "demoqa") && env("PLAYWRIGHT_BROWSER") is { Length: > 0 } browser
            ? browser.ToLowerInvariant() : null;

    public static string? RunnerFor(Func<string, string?> env) =>
        env("ImageOS")?.StartsWith("ubuntu", StringComparison.OrdinalIgnoreCase) == true ? "Ubuntu" : env("RUNNER_OS");
}
