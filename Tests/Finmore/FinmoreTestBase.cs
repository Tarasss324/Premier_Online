using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using TestProject.Action;
using TestProject.Config;
using TestProject.Pages.Finmore;

namespace TestProject.Tests.Finmore;

[Category("Finmore")]
[Category("Regression")]
[NonParallelizable]
public abstract class FinmoreTestBase : PageTest
{
    protected FinmorePage App { get; private set; } = null!;
    protected (string Email, string Password) Account => FinmoreTestConfig.Account
        ?? throw new InvalidOperationException("Finmore account precondition was not satisfied.");

    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ViewportSize = new() { Width = 1280, Height = 900 },
        Locale = "uk-UA"
    };

    [SetUp]
    public async Task OpenFinmoreAsync()
    {
        var properties = TestContext.CurrentContext.Test.Properties;
        if (properties.Get("AuthOperations") is not null && !FinmoreTestConfig.AllowAuthOperations)
            Assert.Ignore("Finmore submit/login/logout requires FINMORE_ALLOW_AUTH_OPERATIONS=true and approved data/attempt budget.");
        if (properties.Get("AccountA") is not null && FinmoreTestConfig.Account is null)
            Assert.Ignore("Provide an approved synthetic FINMORE_USER_EMAIL / FINMORE_USER_PASSWORD profile.");
        if (properties.Get("AbsentEmail") is not null && string.IsNullOrWhiteSpace(FinmoreTestConfig.AbsentEmail))
            Assert.Ignore("Provide FINMORE_ABSENT_EMAIL guaranteed absent in the controlled fixture.");

        App = new FinmorePage(Page, new Clicker(Page, TestLogger.For<Clicker>()));
        await App.OpenAsync();
        await Expect(App.Login.Root).ToBeVisibleAsync();
    }

    protected async Task ExpectGuestAsync()
    {
        await Expect(App.Application).ToBeHiddenAsync();
        await Expect(App.PrivateContent).ToBeHiddenAsync();
        await Expect(App.UserMenu).ToBeHiddenAsync();
    }

    protected async Task ExpectProfileAsync()
    {
        await Expect(App.Application).ToBeVisibleAsync();
        await Expect(App.Login.Root).ToBeHiddenAsync();
        await Expect(App.UserMenu).ToBeVisibleAsync();
        await App.UserMenu.ClickAsync();
        // Compare only a boolean to avoid exposing profile data in an assertion log.
        var matches = string.Equals((await App.UserEmail.InnerTextAsync()).Trim(), Account.Email,
            StringComparison.Ordinal);
        Assert.That(matches, Is.True, "The active profile must match the configured synthetic profile.");
    }
}
