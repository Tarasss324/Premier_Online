using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using TestProject.Action;
using TestProject.Components;
using TestProject.Config;
using TestProject.Pages;

namespace TestProject.Tests;

[Category("Premier")]
[Category("UI")]
[Category("Regression")]
public abstract class UiTestBase : PageTest
{
    protected HomePage Home { get; private set; } = null!;
    protected HeaderComponent Header { get; private set; } = null!;
    protected RegistrationPage Registration { get; private set; } = null!;
    protected SignInPage SignIn { get; private set; } = null!;
    protected Clicker Click { get; private set; } = null!;
    public override BrowserNewContextOptions ContextOptions()
    {
        return new()
        {
            ViewportSize = new ViewportSize { Width = 1280, Height = 720 },
            Locale = "en-US"
        };
    }

    [SetUp]
    public async Task OpenHomePageAsync()
    {
        // Validate the configured environment before sending any requests.
        _ = TestConfig.BaseUrl;
        Click = new Clicker(Page, TestLogger.For<Clicker>());
        Home = new HomePage(Page);
        Header = new HeaderComponent(Page);
        Registration = new RegistrationPage(Page, Click);
        SignIn = new SignInPage(Page, Click);
        await Home.OpenHomePageAsync();
    }
}
