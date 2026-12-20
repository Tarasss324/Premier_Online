using Microsoft.Playwright;

namespace TestProject.Components.Finmore;

// Test IDs verified in the public resource index-DwKNUSVC.js (product-analysis SRC-003).
// Runtime visibility/uniqueness is asserted by each test; no locators from other sites.
public sealed class FinmoreLoginComponent(IPage page)
{
    public ILocator Root => page.GetByTestId("login-page");
    public ILocator Form => Root.GetByTestId("login-form");
    public ILocator Email => Form.GetByTestId("login-email-input");
    public ILocator Password => Form.GetByTestId("login-password-input");
    public ILocator Submit => Form.GetByTestId("login-submit-button");
    public ILocator TogglePassword => Form.GetByTestId("toggle-password-visibility");
    public ILocator EmailError => Form.GetByTestId("email-error");
    public ILocator PasswordError => Form.GetByTestId("password-error");
    public ILocator GeneralError => Root.GetByTestId("login-error");
    public ILocator Register => Root.GetByTestId("switch-to-register-button");
}
