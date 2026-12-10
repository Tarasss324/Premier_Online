using Microsoft.Playwright;

namespace TestProject.Components;

public sealed class SignInFormComponent(IPage page)
{
    public const string InvalidCredentialsMessage =
        "Invalid email or password.";

    private ILocator Root => page.GetByRole(AriaRole.Main);
    internal ILocator Heading => Root.GetByRole(AriaRole.Heading, new() { Name = "Sign in", Exact = true });
    private ILocator Form => Root.Locator("form");
    internal ILocator Email => Form.Locator("input[name='email']");
    internal ILocator Password => Form.Locator("input[name='password']");
    internal ILocator SignInButton => Form.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true });
    internal ILocator AuthenticationError => Form.GetByText(InvalidCredentialsMessage, new() { Exact = true });
    internal ILocator EmailRequiredMessage => Form.GetByText("Please enter your email address.", new() { Exact = true });
    internal ILocator PasswordRequiredMessage => Form.GetByText("Please enter your password.", new() { Exact = true });
    internal ILocator ValidationErrors => Form.Locator(".text-red-500");

}
