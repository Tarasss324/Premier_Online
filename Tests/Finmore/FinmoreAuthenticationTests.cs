using NUnit.Framework;

namespace TestProject.Tests.Finmore;

[TestFixture]
[Category("E2E")]
public sealed class FinmoreAuthenticationTests : FinmoreTestBase
{
    [TestCase(TestName = "AUTH-001_ValidLoginOpensDashboardAsync"), Category("Smoke"), Property("CaseId", "AUTH-001"), Property("Priority", "Critical")]
    [Property("AuthOperations", "true"), Property("AccountA", "true")]
    public async Task ValidLoginOpensDashboardAsync()
    {
        await App.SignInAsync(Account.Email, Account.Password);

        await Expect(App.Dashboard).ToBeVisibleAsync();
        await Expect(App.Dashboard).ToHaveTextAsync("Панель управління");
        await ExpectProfileAsync();
    }
}
