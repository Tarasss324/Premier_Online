using System.Text.RegularExpressions;

namespace TestReporting;

internal static class TestDiagnostics
{
    private static readonly (string Pattern, string Name, string Description)[] Reasons =
    [
        (@"\bTimeoutException\b|timed out|timeout .{0,40} exceeded", "TimeoutException", "Перевищено час очікування."),
        (@"\b(?:AssertionException|MultipleAssertException)\b|(?:^|\n)\s*Expected:", "AssertionException", "Перевірка очікуваного результату не пройшла."),
        (@"\bLocatorNotFound\b|locator (?:was not found|could not be resolved)", "LocatorNotFound", "Елемент не знайдено."),
        (@"\bPlaywrightException\b", "PlaywrightException", "Помилка виконання Playwright."),
        (@"\bHttpRequestException\b", "HttpRequestException", "Помилка HTTP-запиту."),
        (@"\bInvalidOperationException\b", "InvalidOperationException", "Операція недоступна в поточному стані."),
        (@"\bNotImplementedException\b", "NotImplementedException", "Операцію не реалізовано."),
        (@"\bOperationCanceledException\b", "OperationCanceledException", "Операцію скасовано.")
    ];

    public static (string Name, string Description)? Classify(string error)
    {
        foreach (var (pattern, name, description) in Reasons)
        {
            if (Regex.IsMatch(error, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return (name, description);
        }
        return null;
    }

    public static ProblemTest ForNotification(TestResult test)
    {
        // The NUnit method is source code metadata. TRX display names can contain input data.
        var name = (test.Method ?? "").Split('(', 2)[0].Split('.').Last();
        if (!Regex.IsMatch(name, @"\A[\p{L}_][\p{L}\p{N}_]*\z"))
            name = "Назва недоступна";
        var caseId = Regex.Match(test.Name, @"\AAUTH-\d{3}(?:_|$)");
        if (caseId.Success) name = caseId.Value.TrimEnd('_') + " · " + name;
        var reason = Classify(test.Error)?.Name ?? test.State switch
        {
            TestStatus.Broken when test.Outcome == "Timeout" => "Перевищено час очікування",
            TestStatus.Broken => "Виконання тесту перервано",
            _ => "Перевірка не пройшла"
        };
        return new(name, reason);
    }
}
