using NUnit.Framework;
using TestProject.TestData;

namespace TestProject.Tests;

[TestFixture]
public class RegistrationTests : UiTestBase
{
    [Test]
    public async Task RegistrationFormAcceptsValidData()
    {
        await Registration.OpenAsync();
        var data = RegistrationData.Create();
        var form = Registration.Form;
        await FillRegistrationFormAsync(data);

        await Expect(form.FirstName).ToHaveValueAsync(data.FirstName);
        await Expect(form.LastName).ToHaveValueAsync(data.LastName);
        await Expect(form.Email).ToHaveValueAsync(data.Email);
        await Click.ShouldHaveValueAsync(form.Password, data.Password, "Password field", isSensitive: true);
        await Click.ShouldHaveValueAsync(form.RepeatPassword, data.Password, "Repeat password field", isSensitive: true);
    }

    [Test]
    [Explicit("Requires a registration environment configured with reCAPTCHA test keys; prod rejects automated registration.")]
    public async Task RegistrationSucceedsWithValidData()
    {
        await Registration.OpenAsync();
        var data = RegistrationData.Create();
        var form = Registration.Form;
        await FillRegistrationFormAsync(data);
        await Click.ClickAsync(form.ContinueButton, "Continue button");

        await Expect(form.SuccessMessage).ToContainTextAsync($"Thank you, {data.FirstName}.");
        await Expect(form.SuccessMessage).ToContainTextAsync("Please check your email for your Activation Button.");
        await Expect(form.ValidationErrors).ToHaveCountAsync(0);
    }

    [Test]
    public async Task RegistrationFormRejectsDifferentPasswords()
    {
        await Registration.OpenAsync();
        await FillRegistrationFormAsync(RegistrationData.Create(), "DifferentPass123");
        await Click.ClickAsync(Registration.Form.ContinueButton, "Continue button");

        await Expect(Registration.Form.PasswordMismatchMessage).ToBeVisibleAsync();
    }

    private async Task FillRegistrationFormAsync(RegistrationData data, string? repeatedPassword = null)
    {
        var form = Registration.Form;
        await Click.FillAsync(form.FirstName, data.FirstName, "First name");
        await Click.FillAsync(form.LastName, data.LastName, "Last name");
        await Click.FillAsync(form.Email, data.Email, "Email");
        await Click.FillAsync(form.Password, data.Password, "Password", isSensitive: true);
        await Click.FillAsync(form.RepeatPassword, repeatedPassword ?? data.Password, "Repeat password", isSensitive: true);
    }
}
