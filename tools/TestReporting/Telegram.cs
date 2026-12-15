using System.Net.Http.Json;
using System.Text.Json;

namespace TestReporting;

internal static class Telegram
{
    private const string Fallback = "Звіт недоступний: помилка підготовки або формування звіту.";

    public static async Task SendAsync(Func<string, string?> env, HttpClient client)
    {
        var token = env("TELEGRAM_BOT_TOKEN");
        var chat = env("TELEGRAM_CHAT_ID");
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(chat))
            throw new ReportingException("Telegram secrets are missing; notification was not sent.");

        var path = env("TELEGRAM_SUMMARY_PATH") ?? Path.Combine("test-report", "telegram-summary.txt");
        string? summary = null;
        try
        {
            if (File.Exists(path))
                summary = (await File.ReadAllTextAsync(path)).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine("::warning::Could not read the Telegram summary; sending the fallback.");
        }

        var message = BuildMessage(summary, env, PullRequest(env("GITHUB_EVENT_PATH")));
        try
        {
            using var response = await client.PostAsJsonAsync($"https://api.telegram.org/bot{token}/sendMessage", new { chat_id = chat, text = message });
            if (!response.IsSuccessStatusCode)
                throw new ReportingException($"Telegram rejected the notification (HTTP {(int)response.StatusCode}).");
            using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync());
            if (!result.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                throw new ReportingException("Telegram rejected the notification.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or UriFormatException)
        {
            throw new ReportingException("Telegram notification failed; check connectivity, token and chat access.");
        }
        Console.WriteLine("Telegram notification delivered.");
    }

    public static string BuildMessage(string? summary, Func<string, string?> env, int? pr = null)
    {
        var context = $"{env("GITHUB_REPOSITORY")}\n{env("GITHUB_EVENT_NAME")} | {ReportLinks.Branch(env)}";
        if (pr.HasValue)
            context += $" | PR #{pr}";
        var url = ReportLinks.Https(env("WEB_REPORT_URL"));
        string footer;
        if (url is not null && env("PUBLICATION_RESULT") == "success")
            footer = $"Вебзвіт: {url}";
        else
        {
            var reason = env("PUBLICATION_RESULT") == "skipped" ? "публікацію вимкнено або пропущено" : "публікацію не підтверджено";
            footer = $"Вебзвіт недоступний ({reason}).";
            if (ReportLinks.Https(env("WEB_ARTIFACT_URL")) is { } artifact)
                footer += $"\nHTML-артефакт (може вимагати входу в GitHub): {artifact}";
        }
        if (ReportLinks.Actions(env) is { } run)
            footer += $"\n{run}";
        if (string.IsNullOrWhiteSpace(summary))
            summary = env("TEST_JOB_RESULT") == "failure" ? "GitHub Actions повідомляє про помилку в тестовому завданні." : Fallback;

        var budget = 4096 - context.Length - footer.Length - 2;
        if (summary.Length > budget)
        {
            var limit = Math.Max(0, budget - 1);
            if (limit > 0 && char.IsHighSurrogate(summary[limit - 1]))
                limit--;
            summary = summary[..limit] + "…";
        }
        return $"{context}\n{summary}\n{footer}";
    }

    private static int? PullRequest(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            return document.RootElement.TryGetProperty("number", out var number) &&
                   number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var value) && value > 0 ? value : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
