using System.Text.RegularExpressions;
using Microsoft.Playwright;
using TestProject.Action;
using TestProject.Components;

namespace TestProject.Pages;

public sealed class SignInPage(IPage page, Clicker click)
{
    public const string LoginUrlPattern = @"(?:action/dologin|login\.php)";
    public SignInFormComponent Form { get; } = new(page);

    internal ILocator ProfileCompletionHeading => page.GetByRole(
        AriaRole.Heading, new() { Name = "Complete your profile", Exact = false });

    internal ILocator EventEmailRequiredHeading => page.GetByRole(
        AriaRole.Heading, new() { Name = "Event Email Address Required", Exact = true });

    public async Task OpenAsync()
    {
        var header = new HeaderComponent(page);
        await click.ClickAsync(header.SignInLink, "Sign in link");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex(LoginUrlPattern));
        await click.ShouldBeVisibleAsync(Form.Heading, "Sign in heading");
        await click.ShouldBeVisibleAsync(Form.Email, "Email field");
        await click.ShouldBeVisibleAsync(Form.Password, "Password field");
        await click.ShouldBeVisibleAsync(Form.SignInButton, "Sign in button");
    }
}
