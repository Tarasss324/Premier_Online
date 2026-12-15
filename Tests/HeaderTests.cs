using NUnit.Framework;
using TestProject.Config;

namespace TestProject.Tests;

[TestFixture]
public class HeaderTests : UiTestBase
{
    [Test]
    public async Task HeaderIsVisible()
    {
        await Expect(Header.Root).ToBeVisibleAsync();
        await Expect(Header.Logo).ToHaveAttributeAsync("href", "/");
        await Expect(Header.LogoImage).ToHaveAttributeAsync("alt", "Premier Online");
    }

    [Test]
    public async Task MobileMenuOpens()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Click.ClickAsync(
            Header.MenuButton,
            "Mobile menu button");
        await Expect(Header.MobileMenu).ToBeVisibleAsync();
        await Expect(Header.MobileMenuNavigation).ToBeVisibleAsync();
        await Expect(Header.MobileMenuEventsLink).ToBeVisibleAsync();
    }

    [Test]
    public async Task HeaderLinksAreVisible()
    {
        foreach (var name in new[] { "Events", "Ratings", "Help", "عربى" })
        {
            await Expect(Header.HeaderItem(name)).ToBeVisibleAsync();
        }
    }

    [TestCase("Events", "/calendar")]
    [TestCase("Ratings", "/event-ratings")]
    public async Task HeaderLinkNavigatesCorrectly(string linkName, string expectedPath)
    {
        await Click.ClickAsync(
            Header.HeaderItem(linkName),
            $"Header link: {linkName}");

        await Expect(Page).ToHaveURLAsync($"{TestConfig.BaseUrl}{expectedPath}");
    }

    [Test]
    public async Task HelpOpensSupportChat()
    {
        await Click.ClickAsync(Header.HeaderItem("Help"), "Help menu item");
        await Header.WaitForHelpChatOpenAsync();
    }
}
