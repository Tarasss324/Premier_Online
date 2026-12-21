using System.Text;
using System.Text.Json;
using DotNetEnv;
using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.Components;
using TestProject.Config;
using TestProject.TestData;

namespace TestProject.Tests;

[Category("WordPress")]
[Category("API")]
[Category("Regression")]
public abstract class ApiTestBase
{
    protected static string BaseUrl => SiteCatalog.FixedUri("WordPress").AbsoluteUri;

    private IPlaywright? _playwright;
    private IAPIRequestContext? _api;
    private IAPIRequestContext? _anonymous;
    private OwnedPostRegistry ownedPosts = new();

    protected PostsApiComponent Posts { get; private set; } = null!;
    protected PostsApiComponent AnonymousPosts { get; private set; } = null!;
 
    [SetUp]
    public async Task BaseSetUpAsync()
    {
        ownedPosts = new OwnedPostRegistry();
        _playwright = null;
        _api = null;
        _anonymous = null;
        var projectDirectory = TestConfig.FindProjectDirectory();
        var envFile = projectDirectory is null ? null : Path.Combine(projectDirectory, ".env");
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (envFile is not null && File.Exists(envFile))
        {
            foreach (var pair in Env.NoEnvVars().Load(envFile))
                values[pair.Key] = pair.Value;
        }

        string Required(string key)
        {
            var value = Environment.GetEnvironmentVariable(key) ?? values.GetValueOrDefault(key);
            if (string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException(
                    $"Set {key} in the process environment or the project-local .env file to run API tests.");

            return value;
        }

        var username = Required("WP_USER");
        var password = Required("WP_APP_PASSWORD");
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));

        try
        {
            _playwright = await Playwright.CreateAsync();
            _api = await _playwright.APIRequest.NewContextAsync(new()
            {
                BaseURL = BaseUrl,
                ExtraHTTPHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Basic {token}",
                    ["Content-Type"] = "application/json"
                }
            });
            _anonymous = await _playwright.APIRequest.NewContextAsync(new() { BaseURL = BaseUrl });
            Posts = new PostsApiComponent(_api, ownedPosts.Track, ownedPosts.MarkDeleted);
            AnonymousPosts = new PostsApiComponent(_anonymous, ownedPosts.Track, ownedPosts.MarkDeleted);
        }
        catch (PlaywrightException)
        {
            try { await DisposeContextsAsync(); }
            catch (PlaywrightException) { TestContext.Error.WriteLine("API setup cleanup also failed; original setup error retained."); }
            throw;
        }
    }

    [TearDown]
    public async Task BaseTearDownAsync()
    {
        var primaryFailed = TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Failed;
        try
        {
            var failures = await ownedPosts.CleanupAsync(async id =>
            {
                var response = await Posts.DeleteAsync(id);
                try { return response.Status; }
                finally { await response.DisposeAsync(); }
            });
            if (failures.Count > 0)
            {
                var message = "Cleanup failed for owned test post IDs: " + string.Join(", ", failures);
                if (primaryFailed) TestContext.Error.WriteLine(message);
                else Assert.Fail(message);
            }
        }
        finally
        {
            try { await DisposeContextsAsync(); }
            catch (PlaywrightException) when (primaryFailed)
            {
                TestContext.Error.WriteLine("API context disposal failed; original test error retained.");
            }
        }
    }

    private async Task DisposeContextsAsync()
    {
        try
        {
            if (_anonymous is not null) await _anonymous.DisposeAsync();
        }
        finally
        {
            try { if (_api is not null) await _api.DisposeAsync(); }
            finally { _playwright?.Dispose(); }
        }
    }

    protected static async Task<JsonElement> JsonOf(IAPIResponse response) =>
        (await response.JsonAsync())!.Value;
}
