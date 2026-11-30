using Microsoft.Playwright;

namespace TestProject.Action
{
    public sealed class ClickActions(IPage page)
        : BasePage(page, TestLogger.For<ClickActions>())
    {
        public Task ByRoleAsync(
            ILocator scope,
            AriaRole role,
            string name,
            LocatorClickOptions? options = null)
        {
            return ClickByRoleAsync(scope, role, name, options);
        }

        public Task ByTextAsync(
            ILocator scope,
            string text,
            LocatorClickOptions? options = null)
        {
            return ClickByTextAsync(scope, text, options);
        }
    }
}