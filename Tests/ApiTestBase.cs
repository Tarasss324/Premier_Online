using System.Text;
using System.Text.Json;
using DotNetEnv;
using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.Components;
using TestProject.Config;

namespace TestProject.Tests;

[Category("API")]
[Category("Regression")]
public abstract class ApiTestBase
{
    protected const string BaseUrl = "https://dev.emeli.in.ua/wp-json/wp/v2/";

    private IPlaywright _playwright = null!;
    private IAPIRequestContext _api = null!;
    private IAPIRequestContext _anonymous = null!;

    protected PostsApiComponent Posts { get; private set; } = null!;
    protected PostsApiComponent AnonymousPosts { get; private set; } = null!;
 
    [OneTimeSetUp]
    public async Task BaseSetUp()
    {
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

        Posts = new PostsApiComponent(_api);
        AnonymousPosts = new PostsApiComponent(_anonymous);

        TestContext.WriteLine($"Testing API base URL: {BaseUrl}");
    }
 
    [OneTimeTearDown]
    public async Task BaseTearDown()
    {
        if (_api is not null)
            await _api.DisposeAsync();
        if (_anonymous is not null)
            await _anonymous.DisposeAsync();
        _playwright?.Dispose();
    }
 
    protected static async Task<JsonElement> JsonOf(IAPIResponse response) =>
        (await response.JsonAsync())!.Value;
}
