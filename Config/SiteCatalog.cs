using System.Text.Json;

namespace TestProject.Config;

// The runner and fixed-target fixtures read the same catalog. Premier's environment
// URL still goes through TestEnvironment/EnvironmentPolicy, never a fallback target.
internal static class SiteCatalog
{
    private static readonly Lazy<IReadOnlyDictionary<string, SiteDefinition>> Sites = new(() =>
        JsonSerializer.Deserialize<Dictionary<string, SiteDefinition>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Config", "sites.json")))
        ?? throw new InvalidOperationException("Site catalog is missing."));

    internal static Uri FixedUri(string target)
    {
        if (!Sites.Value.TryGetValue(target, out var site))
            throw new InvalidOperationException("Unknown site target.");
        if (!Uri.TryCreate(site.Url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            throw new InvalidOperationException("Site requires a fixed HTTPS URL or its explicit environment configuration.");
        return uri;
    }

    private sealed record SiteDefinition(string? Url);
}
