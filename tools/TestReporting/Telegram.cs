using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TestReporting;

internal static class Telegram
{
    public static async Task SendAsync(Func<string, string?> env, HttpClient client)
    {
        var token = env("TELEGRAM_BOT_TOKEN");
        var chat = env("TELEGRAM_CHAT_ID");
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(chat))
            throw new ReportingException("Telegram secrets are missing; notification was not sent.");

        var message = await FormatAsync(env);
        var payload = new DeliveryPayload(chat, message.Text, message.ParseMode, message.Keyboard);
        try
        {
            using var response = await client.PostAsJsonAsync($"https://api.telegram.org/bot{token}/sendMessage", payload);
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

    public static async Task<string> PreviewAsync(Func<string, string?> env)
    {
        var message = await FormatAsync(env);
        return JsonSerializer.Serialize(message, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static async Task<TelegramMessage> FormatAsync(Func<string, string?> env)
    {
        var path = env("TELEGRAM_SUMMARY_PATH") ?? Path.Combine("test-report", RunNotification.FileName);
        RunNotification? run = null;
        try
        {
            if (File.Exists(path))
            {
                using var file = File.OpenRead(path);
                if (file.Length <= 128_000)
                    run = await JsonSerializer.DeserializeAsync<RunNotification>(file);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // A missing or unreadable summary yields the infrastructure message.
        }
        return TelegramFormat.Build(run, env);
    }

    private sealed record DeliveryPayload(
        [property: JsonPropertyName("chat_id")] string Chat,
        [property: JsonPropertyName("text")] string Text,
        [property: JsonPropertyName("parse_mode")] string ParseMode,
        [property: JsonPropertyName("reply_markup"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TelegramKeyboard? Keyboard);
}
