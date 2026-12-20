using System.Text.RegularExpressions;
using NUnit.Framework;
using TestProject.Config;

namespace TestProject.Tests;

[TestFixture]
public class HomePageTests : UiTestBase
{
    [Test, Category("Smoke")]
    public async Task HomePageOpensSuccessfully()
    {
        await Expect(Page).ToHaveURLAsync($"{TestConfig.BaseUrl}/");
        await Expect(Page).ToHaveTitleAsync(
            "Premier Online - leading provider of online event registration for sports events");
    }

    [Test]
    public async Task ArabicLanguageIsApplied()
    {
        await Click.ClickAsync(
            Header.HeaderItem("عربى"),
            "Arabic language link");

        await Expect(Home.Html).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Header.SearchInput).ToHaveAttributeAsync(
            "placeholder", new Regex(@"^\s*البحث عن طريق اسم الحدث أو المنظم\s*$"));
        await Expect(Header.HeaderItem("الفعاليات")).ToBeVisibleAsync();
        await Expect(Header.HeaderItem("مساعدة")).ToBeVisibleAsync();
        await Expect(Header.HeaderItem("English")).ToBeVisibleAsync();
    }
}
