using System.Text.RegularExpressions;
using NUnit.Framework;
using TestProject.Components;
using TestProject.Pages;
using TestProject.TestData;

namespace TestProject.Tests;

[TestFixture]
public class SignInTests : UiTestBase
{
    [Test]
    public async Task SignInPageOpensSuccessfully()
    {
        await SignIn.OpenAsync();
        await Expect(Page).ToHaveTitleAsync("Login");
    }

    [Test]
    public async Task SignInRejectsEmptyCredentials()
    {
        await SignIn.OpenAsync();
        await Click.ClickAsync(SignIn.Form.SignInButton, "Sign in button");
        await Expect(SignIn.Form.EmailRequiredMessage).ToBeVisibleAsync();
        await Expect(SignIn.Form.PasswordRequiredMessage).ToBeVisibleAsync();
    }

    [Test]
    public async Task SignInRejectsInvalidCredentials()
    {
        await SignIn.OpenAsync();
        await Click.FillAsync(
            SignIn.Form.Email,
            $"invalid-{Guid.NewGuid():N}@example.com",
            "Email");
        await Click.FillAsync(
            SignIn.Form.Password,
            "WrongPassword123",
            "Password",
            isSensitive: true);
        await Click.ClickAsync(SignIn.Form.SignInButton, "Sign in button");
        await Expect(SignIn.Form.AuthenticationError).ToContainTextAsync(SignInFormComponent.InvalidCredentialsMessage);
    }

    [Test, Category("Smoke")]
    public async Task SignInSucceedsWithValidCredentials()
    {
        var credentials = await TestCredentials.LoadAsync();
        await SignIn.OpenAsync();
        await Click.FillAsync(SignIn.Form.Email, credentials.Email, "Email", isSensitive: true);
        await Click.FillAsync(
            SignIn.Form.Password,
            credentials.Password,
            "Password",
            isSensitive: true);
        await Click.ClickAsync(SignIn.Form.SignInButton, "Sign in button");

        await Expect(Page).Not.ToHaveURLAsync(new Regex(SignInPage.LoginUrlPattern));
        await Expect(SignIn.Form.AuthenticationError).ToHaveCountAsync(0);
        await Expect(SignIn.Form.ValidationErrors).ToHaveCountAsync(0);
        // A successful login may first require completing the test account's profile.
        await Expect(Header.SignOutLink
            .Or(SignIn.ProfileCompletionHeading)
            .Or(SignIn.EventEmailRequiredHeading).First).ToBeVisibleAsync();
    }
}
