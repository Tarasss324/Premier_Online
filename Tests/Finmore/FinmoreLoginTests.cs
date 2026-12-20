using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.Config;

namespace TestProject.Tests.Finmore;

[TestFixture]
[Category("UI")]
public sealed class FinmoreLoginTests : FinmoreTestBase
{
    private const string SyntheticEmail = "reader@example.test";
    private const string SyntheticPassword = "Synthetic input only";

    [TestCase("", "", true, true, TestName = "AUTH-002_BothFieldsEmpty")]
    [TestCase("", SyntheticPassword, true, false, TestName = "AUTH-002_EmailEmpty")]
    [TestCase("   ", SyntheticPassword, true, false, TestName = "AUTH-002_EmailSpaces")]
    [TestCase(SyntheticEmail, "", false, true, TestName = "AUTH-002_PasswordEmpty")]
    [Property("CaseId", "AUTH-002"), Property("Priority", "High"), Property("AuthOperations", "true")]
    public async Task RequiredFieldsAsync(string email, string password, bool emailMissing, bool passwordMissing)
    {
        await App.FillAsync(email, password);
        await App.SubmitAsync();

        if (emailMissing) await ExpectFieldErrorAsync(App.Login.Email, App.Login.EmailError);
        else await Expect(App.Login.EmailError).ToBeHiddenAsync();
        if (passwordMissing) await ExpectFieldErrorAsync(App.Login.Password, App.Login.PasswordError);
        else await Expect(App.Login.PasswordError).ToBeHiddenAsync();
        await Expect(App.Login.Root).ToBeVisibleAsync();
        await ExpectGuestAsync();
    }

    [TestCase("plain-address", TestName = "AUTH-003_MissingAt")]
    [TestCase("@example.test", TestName = "AUTH-003_MissingLocalPart")]
    [TestCase("reader@", TestName = "AUTH-003_MissingDomain")]
    [Property("CaseId", "AUTH-003"), Property("Priority", "High"), Property("AuthOperations", "true")]
    public async Task InvalidEmailFormatAsync(string email)
    {
        await App.FillAsync(email, SyntheticPassword);
        await App.SubmitAsync();

        await ExpectFieldErrorAsync(App.Login.Email, App.Login.EmailError);
        await ExpectGuestAsync();
    }

    [TestCase("leading", TestName = "AUTH-004_LeadingSpace")]
    [TestCase("trailing", TestName = "AUTH-004_TrailingSpace")]
    [TestCase("both", TestName = "AUTH-004_BothSpaces")]
    [Property("CaseId", "AUTH-004"), Property("Priority", "High")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task EmailEdgeSpacesAsync(string variant)
    {
        var email = variant switch
        {
            "leading" => " " + Account.Email,
            "trailing" => Account.Email + " ",
            _ => " " + Account.Email + " "
        };
        await App.SignInAsync(email, Account.Password);

        await ExpectProfileAsync();
    }

    [TestCase(TestName = "AUTH-005_DomainCaseDoesNotChangeIdentityAsync"), Property("CaseId", "AUTH-005"), Property("Priority", "High")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task DomainCaseDoesNotChangeIdentityAsync()
    {
        var separator = Account.Email.LastIndexOf('@');
        Assert.That(separator, Is.GreaterThan(0), "Configured email must have a local part and domain.");
        var domain = Account.Email[(separator + 1)..];
        Assert.That(domain.Any(char.IsAsciiLetter), Is.True, "Domain-case fixture requires ASCII letters.");
        var changedDomain = new string(domain.Select(c => char.IsAsciiLetter(c)
            ? (char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)) : c).ToArray());
        await App.SignInAsync(Account.Email[..(separator + 1)] + changedDomain, Account.Password);

        await ExpectProfileAsync();
    }

    [TestCase("case", TestName = "AUTH-006_PasswordCase")]
    [TestCase("leading", TestName = "AUTH-006_PasswordLeadingSpace")]
    [TestCase("trailing", TestName = "AUTH-006_PasswordTrailingSpace")]
    [Property("CaseId", "AUTH-006"), Property("Priority", "High")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task PasswordIsNotNormalizedAsync(string variant)
    {
        var changed = Account.Password;
        if (variant == "case")
        {
            var index = Array.FindIndex(changed.ToCharArray(), char.IsAsciiLetter);
            Assert.That(index, Is.GreaterThanOrEqualTo(0), "Password-case fixture requires an ASCII letter.");
            var characters = changed.ToCharArray();
            characters[index] = char.IsUpper(characters[index])
                ? char.ToLowerInvariant(characters[index]) : char.ToUpperInvariant(characters[index]);
            changed = new string(characters);
        }
        else changed = variant == "leading" ? " " + changed : changed + " ";
        await App.SignInAsync(Account.Email, changed);

        await Expect(App.Login.GeneralError).ToBeVisibleAsync();
        await ExpectGuestAsync();
    }

    [TestCase(TestName = "AUTH-007_CredentialFailuresUseSameMessageAsync"), Property("CaseId", "AUTH-007"), Property("Priority", "High")]
    [Property("AuthOperations", "true"), Property("AccountA", "true"), Property("AbsentEmail", "true")]
    public async Task CredentialFailuresUseSameMessageAsync()
    {
        var messages = new List<string>();
        // Each attempt gets its own guest context; neither attempt depends on a prior test.
        foreach (var email in new[] { Account.Email, FinmoreTestConfig.AbsentEmail! })
        {
            var context = await Browser.NewContextAsync(ContextOptions());
            try
            {
                var page = await context.NewPageAsync();
                var app = new Pages.Finmore.FinmorePage(page,
                    new Action.Clicker(page, Action.TestLogger.For<Action.Clicker>()));
                await app.OpenAsync();
                await app.SignInAsync(email, Account.Password + "-not-the-password");
                await Expect(app.Login.GeneralError).ToBeVisibleAsync();
                await Expect(app.Application).ToBeHiddenAsync();
                messages.Add(Regex.Replace((await app.Login.GeneralError.InnerTextAsync()).Trim(), @"\s+", " "));
            }
            finally { await context.CloseAsync(); }
        }

        // Compare a boolean: a product error must not disclose credentials into TRX output.
        Assert.That(messages[0].Length > 0 && messages[0] == messages[1], Is.True,
            "Unknown email and wrong password must produce the same non-empty message.");
    }

    [TestCase(TestName = "AUTH-009_PasswordIsMaskedInitiallyAsync"), Property("CaseId", "AUTH-009"), Property("Priority", "Medium")]
    public async Task PasswordIsMaskedInitiallyAsync()
    {
        await App.FillAsync("", SyntheticPassword);

        await Expect(App.Login.Password).ToHaveAttributeAsync("type", "password");
    }

    [TestCase(TestName = "AUTH-010_PasswordTogglePreservesInputWithoutSubmittingAsync"), Property("CaseId", "AUTH-010"), Property("Priority", "Medium")]
    public async Task PasswordTogglePreservesInputWithoutSubmittingAsync()
    {
        await App.FillAsync("", SyntheticPassword);
        await App.TogglePasswordAsync();

        await Expect(App.Login.Password).ToHaveAttributeAsync("type", "text");
        await Expect(App.Login.Password).ToHaveValueAsync(SyntheticPassword);
        await App.TogglePasswordAsync();
        await Expect(App.Login.Password).ToHaveAttributeAsync("type", "password");
        await Expect(App.Login.Password).ToHaveValueAsync(SyntheticPassword);
        await Expect(App.Login.Root).ToBeVisibleAsync();
        await Expect(App.Login.EmailError).ToBeHiddenAsync();
        await Expect(App.Login.PasswordError).ToBeHiddenAsync();
        await Expect(App.Login.GeneralError).ToBeHiddenAsync();
        await ExpectGuestAsync();
    }

    [TestCase("enter", TestName = "AUTH-011_Enter")]
    [TestCase("button", TestName = "AUTH-011_Button")]
    [Property("CaseId", "AUTH-011"), Property("Priority", "Medium"), Property("AuthOperations", "true")]
    public async Task SubmitMethodsValidatePasswordAsync(string method)
    {
        Pages.Finmore.FinmorePage.EnsureAuthOperationsAllowed();
        await App.FillAsync(SyntheticEmail, "");
        if (method == "enter") await App.Login.Email.PressAsync("Enter");
        else await App.SubmitAsync();

        await ExpectFieldErrorAsync(App.Login.Password, App.Login.PasswordError);
        await Expect(App.Login.EmailError).ToBeHiddenAsync();
        await ExpectGuestAsync();
    }

    [TestCase(TestName = "AUTH-012_LoginIsKeyboardAccessibleAsync"), Property("CaseId", "AUTH-012"), Property("Priority", "Medium")]
    public async Task LoginIsKeyboardAccessibleAsync()
    {
        await TabToAsync(App.Login.Email);
        await Page.Keyboard.TypeAsync(SyntheticEmail);
        await TabToAsync(App.Login.Password);
        await Page.Keyboard.TypeAsync(SyntheticPassword);
        await TabToAsync(App.Login.TogglePassword);
        await Page.Keyboard.PressAsync("Space");

        await Expect(App.Login.Password).ToHaveAttributeAsync("type", "text");
        await Expect(App.Login.Email).ToHaveValueAsync(SyntheticEmail);
        await Expect(App.Login.Password).ToHaveValueAsync(SyntheticPassword);
        await TabToAsync(App.Login.Submit);
        await Expect(App.Login.Submit).ToBeFocusedAsync();
    }

    [TestCase(TestName = "AUTH-013_LoginFieldsAllowPasteAsync"), Property("CaseId", "AUTH-013"), Property("Priority", "Medium")]
    public async Task LoginFieldsAllowPasteAsync()
    {
        if (Browser.BrowserType.Name != "chromium")
            Assert.Ignore("AUTH-013 requires Chromium clipboard permissions; use the approved manual fallback otherwise.");
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"],
            new() { Origin = FinmoreTestConfig.Url.TrimEnd('/') });
        var previousClipboard = await Page.EvaluateAsync<string>("() => navigator.clipboard.readText()");
        try
        {
            foreach (var (field, value) in new[]
            {
                (App.Login.Email, SyntheticEmail), (App.Login.Password, SyntheticPassword)
            })
            {
                await Page.EvaluateAsync("value => navigator.clipboard.writeText(value)", value);
                await field.FocusAsync();
                await field.PressAsync("ControlOrMeta+V");
                await Expect(field).ToHaveValueAsync(value);
            }
        }
        finally
        {
            await Page.EvaluateAsync("value => navigator.clipboard.writeText(value)", previousClipboard);
        }
    }

    [TestCase("email", TestName = "AUTH-014_EmailErrorLink")]
    [TestCase("password", TestName = "AUTH-014_PasswordErrorLink")]
    [Property("CaseId", "AUTH-014"), Property("Priority", "Medium"), Property("AuthOperations", "true")]
    public async Task ValidationErrorIsLinkedToItsFieldAsync(string missing)
    {
        await App.FillAsync(missing == "email" ? "" : SyntheticEmail,
            missing == "password" ? "" : SyntheticPassword);
        await App.SubmitAsync();
        var field = missing == "email" ? App.Login.Email : App.Login.Password;
        var error = missing == "email" ? App.Login.EmailError : App.Login.PasswordError;

        await ExpectFieldErrorAsync(field, error);
        Assert.That(await App.HasLinkedErrorAsync(field), Is.True,
            "The field must expose a native validation error or a visible, linked error message.");
    }

    [TestCase(TestName = "AUTH-015_EmailRemainsAfterCredentialFailureAsync"), Property("CaseId", "AUTH-015"), Property("Priority", "Medium")]
    [Property("AuthOperations", "true"), Property("AbsentEmail", "true")]
    public async Task EmailRemainsAfterCredentialFailureAsync()
    {
        await App.SignInAsync(FinmoreTestConfig.AbsentEmail!, SyntheticPassword);
        await Expect(App.Login.GeneralError).ToBeVisibleAsync();

        Assert.That(await App.Login.Email.InputValueAsync() == FinmoreTestConfig.AbsentEmail, Is.True,
            "The entered synthetic email must remain after failure.");
    }

    [TestCase(TestName = "AUTH-018_RegistrationAndLoginNavigationAsync"), Property("CaseId", "AUTH-018"), Property("Priority", "Medium")]
    public async Task RegistrationAndLoginNavigationAsync()
    {
        await App.OpenRegistrationAsync();
        await Expect(App.Registration).ToBeVisibleAsync();
        await Expect(App.ReturnToLogin).ToBeVisibleAsync();
        await App.ReturnToLoginAsync();

        await Expect(App.Login.Email).ToBeVisibleAsync();
        await Expect(App.Login.Password).ToBeVisibleAsync();
        await Expect(App.Login.Submit).ToBeVisibleAsync();
    }

    [TestCase(TestName = "AUTH-019_GuestCannotSeePrivateInterfaceAsync"), Category("Smoke"), Property("CaseId", "AUTH-019"), Property("Priority", "Critical")]
    public async Task GuestCannotSeePrivateInterfaceAsync()
    {
        await Expect(App.Login.Root).ToBeVisibleAsync();

        await ExpectGuestAsync();
    }

    [TestCase(TestName = "AUTH-020_LogoutRemovesPrivateInterfaceAsync"), Category("Smoke"), Property("CaseId", "AUTH-020"), Property("Priority", "Critical")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task LogoutRemovesPrivateInterfaceAsync()
    {
        await App.SignInAsync(Account.Email, Account.Password);
        await Expect(App.UserMenu).ToBeVisibleAsync();
        await App.LogoutAsync();

        await ExpectGuestAsync();
        await Expect(App.Login.Root.Or(App.Registration)).ToBeVisibleAsync();
    }

    [TestCase(TestName = "AUTH-021_RepeatedLoginOpensDashboardAsync"), Property("CaseId", "AUTH-021"), Property("Priority", "High")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task RepeatedLoginOpensDashboardAsync()
    {
        await App.SignInAsync(Account.Email, Account.Password);
        await App.OpenAccountsAsync();
        await Expect(App.AccountsContent).ToBeVisibleAsync();
        await App.LogoutAsync();
        await App.SignInAsync(Account.Email, Account.Password);

        await Expect(App.Dashboard).ToBeVisibleAsync();
        await Expect(App.Dashboard).ToHaveTextAsync("Панель управління");
        await Expect(App.AccountsContent).ToBeHiddenAsync();
    }

    [TestCase(TestName = "AUTH-023_NewLoginFormHasNoPreviousPasswordAsync"), Property("CaseId", "AUTH-023"), Property("Priority", "Medium")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task NewLoginFormHasNoPreviousPasswordAsync()
    {
        // PageTest uses a fresh temporary browser profile with no saved passwords.
        // No field clearing or new context is allowed between login and this assertion.
        await App.SignInAsync(Account.Email, Account.Password);
        await Expect(App.UserMenu).ToBeVisibleAsync();
        await App.LogoutAsync();
        if (await App.Registration.IsVisibleAsync()) await App.ReturnToLoginAsync();
        await Expect(App.Login.Password).ToBeVisibleAsync();

        Assert.That(await App.IsPasswordEmptyAsync(), Is.True,
            "The new login form must have an empty password without browser autofill.");
    }

    private async Task ExpectFieldErrorAsync(ILocator field, ILocator customMessage)
    {
        if (!await App.HasNativeErrorAsync(field))
            await Expect(customMessage).ToBeVisibleAsync();
        else
            Assert.That(await App.HasNativeErrorAsync(field), Is.True,
                "A non-empty native field validation message must be available.");
    }

    private async Task TabToAsync(ILocator target)
    {
        // Bounded traversal of the actual focusable UI, without focus() bypassing Tab access.
        var bound = await Page.Locator("input, button, a[href], select, textarea, [tabindex]").CountAsync() + 1;
        for (var index = 0; index < bound; index++)
        {
            await Page.Keyboard.PressAsync("Tab");
            if (await target.EvaluateAsync<bool>("element => element === document.activeElement")) return;
        }
        Assert.Fail("The required login control is not reachable by Tab.");
    }
}
