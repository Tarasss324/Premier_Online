using Microsoft.Playwright;
using TestProject.Action;
using TestProject.Components.Finmore;
using TestProject.Config;

namespace TestProject.Pages.Finmore;

public sealed class FinmorePage(IPage page, Clicker click)
{
    public FinmoreLoginComponent Login { get; } = new(page);
    public ILocator Application => page.GetByTestId("app-container");
    public ILocator Dashboard => page.GetByTestId("dashboard-title");
    public ILocator PrivateContent => page.GetByTestId("main-content");
    public ILocator UserMenu => page.GetByTestId("user-menu-trigger");
    public ILocator UserEmail => page.GetByTestId("user-email");
    public ILocator Logout => page.GetByTestId("logout-button");
    public ILocator Registration => page.GetByTestId("register-page");
    public ILocator ReturnToLogin => Registration.GetByTestId("switch-to-login-button");
    public ILocator AccountsNavigation => page.GetByTestId("nav-accounts");
    public ILocator AccountsContent => page.GetByTestId("accounts-content");

    public Task OpenAsync() => page.GotoAsync(FinmoreTestConfig.Url,
        new() { WaitUntil = WaitUntilState.DOMContentLoaded });

    public async Task FillAsync(string email, string password)
    {
        // Clicker logs exceptions including Playwright call logs. Fill credentials directly
        // and sanitize only Playwright input failures so values never reach test reports.
        try
        {
            await Login.Email.FillAsync(email);
            await Login.Password.FillAsync(password);
        }
        catch (PlaywrightException)
        {
            throw new InvalidOperationException("Finmore credential input failed; values omitted.");
        }
    }

    public Task SubmitAsync()
    {
        EnsureAuthOperationsAllowed();
        return click.ClickAsync(Login.Submit, "Finmore submit");
    }

    public async Task SignInAsync(string email, string password)
    {
        EnsureAuthOperationsAllowed();
        await FillAsync(email, password);
        await SubmitAsync();
    }

    public async Task LogoutAsync()
    {
        EnsureAuthOperationsAllowed();
        await click.ClickAsync(UserMenu, "Finmore user menu");
        await click.ClickAsync(Logout, "Finmore Logout");
    }

    public Task TogglePasswordAsync() => click.ClickAsync(Login.TogglePassword, "Finmore password visibility");
    public Task OpenRegistrationAsync() => click.ClickAsync(Login.Register, "Finmore registration");
    public Task ReturnToLoginAsync() => click.ClickAsync(ReturnToLogin, "Finmore return to login");
    public Task OpenAccountsAsync() => click.ClickAsync(AccountsNavigation, "Finmore accounts");

    public Task<bool> HasNativeErrorAsync(ILocator field) => field.EvaluateAsync<bool>(
        "input => !input.validity.valid && input.validationMessage.length > 0");

    public async Task<bool> HasLinkedErrorAsync(ILocator field)
    {
        return await field.EvaluateAsync<bool>("""
            input => {
                if (!input.validity.valid && input.validationMessage.length > 0) return true;
                const ids = [input.getAttribute('aria-describedby'), input.getAttribute('aria-errormessage')]
                    .filter(Boolean).join(' ').split(/\s+/).filter(Boolean);
                return ids.some(id => {
                    const error = document.getElementById(id);
                    return error && error.textContent.trim().length > 0 && error.getClientRects().length > 0;
                });
            }
            """);
    }

    public Task<bool> IsPasswordEmptyAsync() => Login.Password.EvaluateAsync<bool>("input => input.value.length === 0");

    public static void EnsureAuthOperationsAllowed()
    {
        // Defense in depth: do not rely solely on NUnit parameter/property inheritance.
        if (!FinmoreTestConfig.AllowAuthOperations)
            throw new InvalidOperationException("Finmore auth operations have not been enabled for this run.");
    }
}
