using System.Text.RegularExpressions;

namespace TestReporting;

internal static class ReportLinks
{
    public static string? Https(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch) || "<>\"\\".Contains(ch)))
            return null;

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
               uri.Host.Length > 0 && uri.UserInfo.Length == 0 && !value.Contains('?') && !value.Contains('#')
            ? value
            : null;
    }

    public static string? Actions(Func<string, string?> env)
    {
        var repository = env("GITHUB_REPOSITORY") ?? "";
        var run = env("GITHUB_RUN_ID") ?? "";
        var server = Https(env("GITHUB_SERVER_URL") ?? "https://github.com");
        return server is not null && IsRepository(repository) && IsId(run)
            ? $"{server.TrimEnd('/')}/{repository}/actions/runs/{run}"
            : null;
    }

    public static string? Branch(Func<string, string?> env) =>
        string.IsNullOrEmpty(env("GITHUB_HEAD_REF")) ? env("GITHUB_REF_NAME") : env("GITHUB_HEAD_REF");

    public static bool IsRepository(string value) => Regex.IsMatch(value, @"\A[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+\z");

    public static bool IsId(string value) => Regex.IsMatch(value, @"\A[1-9][0-9]*\z");
}
