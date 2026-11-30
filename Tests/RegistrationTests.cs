using Allure.Net.Commons;
using NUnit.Framework;
using TestProject.TestData;

namespace TestProject.Tests;

[TestFixture]
public class RegistrationTests : UiTestBase
{
    [Test]
    public async Task RegistrationFormAcceptsValidData()
    {
        await OpenRegistrationFormAsync();
        var data = RegistrationData.Create();
        var form = Registration.Form;
        await FillRegistrationFormAsync(data);

        await AllureApi.Step("Verify registration fields contain the entered data", async () =>
        {
            await Expect(form.FirstName).ToHaveValueAsync(data.FirstName);
            await Expect(form.LastName).ToHaveValueAsync(data.LastName);
            await Expect(form.Email).ToHaveValueAsync(data.Email);
            await Click.ShouldHaveValueAsync(form.Password, data.Password, "Password field", isSensitive: true);
            await Click.ShouldHaveValueAsync(
                form.RepeatPassword,
                data.Password,
                "Repeat password field",
                isSensitive: true);
            await AttachScreenshotAsync("Registration field values verified");
        });
    }

    [Test]
    [Explicit("Requires a registration environment configured with reCAPTCHA test keys; prod rejects automated registration.")]
    public async Task RegistrationSucceedsWithValidData()
    {
        await OpenRegistrationFormAsync();
        var data = RegistrationData.Create();
        var form = Registration.Form;
        await FillRegistrationFormAsync(data);
        await AllureApi.Step(
            "Submit the registration form",
            () => Click.ClickAsync(form.ContinueButton, "Continue button"));

        await AllureApi.Step("Verify successful registration and the email activation instruction", async () =>
        {
            await Expect(form.SuccessMessage).ToContainTextAsync($"Thank you, {data.FirstName}.");
            await Expect(form.SuccessMessage).ToContainTextAsync(
                "Please check your email for your Activation Button.");
            await Expect(form.ValidationErrors).ToHaveCountAsync(0);
            await AttachScreenshotAsync("Registration success message");
        });
    }

    [Test]
    public async Task RegistrationFormRejectsDifferentPasswords()
    {
        await OpenRegistrationFormAsync();
        await FillRegistrationFormAsync(RegistrationData.Create(), "DifferentPass123");
        await AllureApi.Step(
            "Submit the registration form with different passwords",
            () => Click.ClickAsync(Registration.Form.ContinueButton, "Continue button"));

        await AllureApi.Step("Verify the password mismatch validation message", async () =>
        {
            await Expect(Registration.Form.PasswordMismatchMessage).ToBeVisibleAsync();
            await AttachScreenshotAsync("Registration password mismatch validation");
        });
    }

    private Task OpenRegistrationFormAsync() =>
        AllureApi.Step("Open the registration form and verify it is ready", async () =>
        {
            await Registration.OpenAsync();
            await AttachScreenshotAsync("Registration form ready");
        });

    private Task FillRegistrationFormAsync(RegistrationData data, string? repeatedPassword = null) =>
        AllureApi.Step(repeatedPassword is null
            ? "Fill the registration form with valid data"
            : "Fill the registration form with different passwords", async () =>
        {
            var form = Registration.Form;
            await Click.FillAsync(form.FirstName, data.FirstName, "First name");
            await Click.FillAsync(form.LastName, data.LastName, "Last name");
            await Click.FillAsync(form.Email, data.Email, "Email");
            await Click.FillAsync(form.Password, data.Password, "Password", isSensitive: true);
            await Click.FillAsync(
                form.RepeatPassword,
                repeatedPassword ?? data.Password,
                "Repeat password",
                isSensitive: true);
            await AttachScreenshotAsync("Registration form after data entry");
        });
}
