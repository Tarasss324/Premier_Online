using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
 
namespace TestProject.Action;
 
public class Clicker
{
    protected readonly IPage Page;
    protected readonly ILogger Logger;

    public Clicker(IPage page, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(logger);

        Page = page;
        Logger = logger;
    }

    // ───────────── CLICK ─────────────

    public async Task ClickAsync(ILocator locator, string elementName, LocatorClickOptions? options = null)
    {
        Logger.LogInformation("Click -> '{Element}'", elementName);

        try
        {
            await EnsureClickableAsync(locator, elementName);
            await locator.ClickAsync(options);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Click FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public Task ClickByRoleAsync(ILocator scope, AriaRole role, string name, LocatorClickOptions? options = null)
        => ClickAsync(scope.GetByRole(role, new() { Name = name }), $"{role}: {name}", options);

    public Task ClickByTextAsync(ILocator scope, string text, LocatorClickOptions? options = null)
        => ClickAsync(scope.GetByText(text), $"Text: {text}", options);

    public async Task ClickAndWaitForUrlAsync(
        ILocator locator,
        string elementName,
        string urlPattern,
        LocatorClickOptions? options = null)
    {
        Logger.LogInformation("Click + wait URL '{Url}' -> '{Element}'", urlPattern, elementName);

        try
        {
            await EnsureClickableAsync(locator, elementName);

            var urlWaitTask = Page.WaitForURLAsync(urlPattern);
            await locator.ClickAsync(options);
            await urlWaitTask;
            Logger.LogDebug("Navigated -> {Url}", Page.Url);
        }
        catch (Exception exception)
        {
            Logger.LogError(
                exception,
                "Click + wait URL FAILED -> '{Element}' (current: {Url})",
                elementName,
                Page.Url);
            throw;
        }
    }

    public async Task DoubleClickAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("DoubleClick -> '{Element}'", elementName);

        try
        {
            await EnsureClickableAsync(locator, elementName);
            await locator.DblClickAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "DoubleClick FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public Task RightClickAsync(ILocator locator, string elementName)
        => ClickAsync(locator, elementName, new() { Button = MouseButton.Right });

    // ───────────── FILL ─────────────

    public async Task FillAsync(
        ILocator locator,
        string value,
        string elementName,
        bool isSensitive = false,
        LocatorFillOptions? options = null)
    {
        Logger.LogInformation("Fill -> '{Element}' = '{Value}'", elementName, isSensitive ? "***" : value);

        try
        {
            await locator.FillAsync(value, options);
        }
        catch (PlaywrightException) when (isSensitive)
        {
            Logger.LogError("Sensitive input failed; values omitted.");
            throw new InvalidOperationException("Sensitive input failed; values omitted.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Fill FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ClearAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("Clear -> '{Element}'", elementName);

        try
        {
            await locator.ClearAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Clear FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task TypeAsync(ILocator locator, string value, string elementName, bool isSensitive = false)
    {
        Logger.LogInformation("Type -> '{Element}' = '{Value}'", elementName, isSensitive ? "***" : value);

        try
        {
            await locator.FocusAsync();
            await locator.PressSequentiallyAsync(value);
        }
        catch (PlaywrightException) when (isSensitive)
        {
            Logger.LogError("Sensitive typing failed; values omitted.");
            throw new InvalidOperationException("Sensitive typing failed; values omitted.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Type FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    // ───────────── VISIBLE / STATE ─────────────

    public async Task ShouldBeVisibleAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("Expect visible -> '{Element}'", elementName);

        try
        {
            await Expect(locator).ToBeVisibleAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect visible FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldBeHiddenAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("Expect hidden -> '{Element}'", elementName);

        try
        {
            await Expect(locator).ToBeHiddenAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect hidden FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldBeEnabledAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("Expect enabled -> '{Element}'", elementName);

        try
        {
            await Expect(locator).ToBeEnabledAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect enabled FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldBeDisabledAsync(ILocator locator, string elementName)
    {
        Logger.LogInformation("Expect disabled -> '{Element}'", elementName);

        try
        {
            await Expect(locator).ToBeDisabledAsync();
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect disabled FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    // ───────────── VALUE / TEXT / ATTRIBUTES ─────────────

    public async Task ShouldHaveValueAsync(
        ILocator locator,
        string expected,
        string elementName,
        bool isSensitive = false)
    {
        Logger.LogInformation(
            "Expect value -> '{Element}' == '{Value}'",
            elementName,
            isSensitive ? "***" : expected);

        try
        {
            await Expect(locator).ToHaveValueAsync(expected);
        }
        catch (PlaywrightException) when (isSensitive)
        {
            Logger.LogError("Sensitive value assertion failed; values omitted.");
            throw new InvalidOperationException("Sensitive value assertion failed; values omitted.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect value FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldHaveTextAsync(ILocator locator, string expected, string elementName)
    {
        Logger.LogInformation("Expect text -> '{Element}' == '{Text}'", elementName, expected);

        try
        {
            await Expect(locator).ToHaveTextAsync(expected);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect text FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldHavePlaceholderAsync(ILocator locator, string expected, string elementName)
    {
        Logger.LogInformation(
            "Expect placeholder -> '{Element}' == '{Placeholder}'",
            elementName,
            expected);

        try
        {
            await Expect(locator).ToHaveAttributeAsync("placeholder", expected);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect placeholder FAILED -> '{Element}'", elementName);
            throw;
        }
    }

    public async Task ShouldHaveUrlAsync(string urlPattern)
    {
        Logger.LogInformation("Expect URL -> '{Url}'", urlPattern);

        try
        {
            await Expect(Page).ToHaveURLAsync(new Regex(urlPattern));
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Expect URL FAILED -> '{Url}'", urlPattern);
            throw;
        }
    }

    private async Task EnsureClickableAsync(ILocator locator, string elementName)
    {
        await ShouldBeVisibleAsync(locator, elementName);
        await ShouldBeEnabledAsync(locator, elementName);
    }

}
