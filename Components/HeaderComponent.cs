using Microsoft.Playwright;

namespace TestProject.Components
{
    public sealed class HeaderComponent(IPage page)
    {
        internal ILocator Root { get; } = page.GetByRole(AriaRole.Banner);
        internal ILocator Logo => Root.GetByRole(AriaRole.Link, new() { Name = "Premier Online", Exact = true });
        internal ILocator LogoImage => Logo.GetByRole(AriaRole.Img);
        internal ILocator SearchInput => Root.GetByRole(AriaRole.Textbox);
        internal ILocator MenuButton => Root.GetByRole(AriaRole.Button, new() { Name = "Menu", Exact = true });
        internal ILocator MobileMenu => Root.Locator("button[aria-label='Menu'] + div");
        internal ILocator MobileMenuNavigation => MobileMenu.Locator("ul");
        internal ILocator MobileMenuEventsLink => MobileMenuNavigation.GetByRole(
            AriaRole.Link,
            new() { Name = "Events", Exact = true });
        internal ILocator HeaderNavigation => Root.GetByRole(AriaRole.Navigation).Locator("ul").First;
        internal ILocator SignInLink => Root.GetByRole(
            AriaRole.Link,
            new() { Name = "Sign in", Exact = true });
        internal ILocator CreateAccountLink => Root.GetByRole(
            AriaRole.Link,
            new() { Name = "Create Account", Exact = true });
        internal ILocator SignOutLink => Root.GetByRole(
            AriaRole.Link,
            new() { Name = "Sign out", Exact = true });
        internal ILocator ProfileLink => Root.Locator("a[href$='/action/personal_details']:visible");

        internal ILocator HeaderItem(string name)
        {
            return HeaderNavigation.GetByText(name, new() { Exact = true });
        }

        internal async Task WaitForHelpChatOpenAsync()
        {
            var state = await page.WaitForFunctionAsync(
                "() => window.fcWidget?.isOpen?.() === true",
                options: new() { Timeout = 30_000 });
            await state.DisposeAsync();
        }

    }
}
