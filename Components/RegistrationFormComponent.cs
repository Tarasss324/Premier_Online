using Microsoft.Playwright;

namespace TestProject.Components;

public sealed class RegistrationFormComponent(IPage page)
{
    private ILocator Root => page.Locator("section.register");
    internal ILocator Heading => Root.GetByRole(AriaRole.Heading, new() { Name = "Create Account", Exact = true });
    internal ILocator FirstName => Root.Locator("#first_name");
    internal ILocator LastName => Root.Locator("#last_name");
    internal ILocator Email => Root.Locator("#email");
    internal ILocator Password => Root.Locator("#password");
    internal ILocator RepeatPassword => Root.Locator("#password_repeat");
    internal ILocator ContinueButton => Root.GetByRole(AriaRole.Button, new() { Name = "Continue", Exact = true });
    internal ILocator ValidationErrors => page.Locator(
        ".uk-alert-danger:visible, .uk-form-danger:visible, [aria-invalid='true']:visible");
    internal ILocator SuccessMessage => page.Locator(".uk-alert-success:visible");
    internal ILocator PasswordMismatchMessage => page.GetByText("Your passwords don't match.");

}
