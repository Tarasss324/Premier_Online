using System.Text.RegularExpressions;
using Microsoft.Playwright;
using TestProject.Action;
using TestProject.Components;

namespace TestProject.Pages;

public sealed class RegistrationPage(IPage page, BasePage click)
{
    public RegistrationFormComponent Form { get; } = new(page);

    public async Task OpenAsync()
    {
        var header = new HeaderComponent(page);
        await click.ClickAsync(header.CreateAccountLink, "Create Account link");
        await Assertions.Expect(page).ToHaveURLAsync(new Regex("register"));
        await click.ShouldBeVisibleAsync(Form.Heading, "Registration heading");
        foreach (var field in new[]
        {
            (Form.FirstName, "First name"),
            (Form.LastName, "Last name"),
            (Form.Email, "Email"),
            (Form.Password, "Password"),
            (Form.RepeatPassword, "Repeat password")
        })
        {
            await click.ShouldBeVisibleAsync(field.Item1, field.Item2);
            await click.ShouldBeEnabledAsync(field.Item1, field.Item2);
        }

        await click.ShouldBeVisibleAsync(Form.ContinueButton, "Continue button");
    }
}
