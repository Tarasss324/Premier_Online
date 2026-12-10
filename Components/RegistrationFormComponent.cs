using Microsoft.Playwright;

namespace TestProject.Components;

public sealed class RegistrationFormComponent(IPage page)
{
    private ILocator Root => page.GetByRole(AriaRole.Main);
    private ILocator Form => Root.Locator("form");
    internal ILocator Heading => Root.GetByRole(AriaRole.Heading, new() { Name = "Create Account", Exact = true });
    internal ILocator FirstName => Form.Locator("input[name='firstName']");
    internal ILocator LastName => Form.Locator("input[name='lastName']");
    internal ILocator Email => Form.Locator("input[name='email']");
    internal ILocator Password => Form.Locator("input[name='password']");
    internal ILocator RepeatPassword => Form.Locator("input[name='repeatPassword']");
    internal ILocator ContinueButton => Form.GetByRole(AriaRole.Button, new() { Name = "Continue", Exact = true });
    internal ILocator ValidationErrors => Root.Locator(".text-red-500");
    internal ILocator SuccessMessage => page.Locator(".uk-alert-success:visible");
    internal ILocator PasswordMismatchMessage => Form.GetByText("Passwords do not match", new() { Exact = true });

}
