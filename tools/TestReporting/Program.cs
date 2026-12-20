using TestReporting;

return await ReportingProgram.RunAsync(args, Environment.GetEnvironmentVariable);

namespace TestReporting
{
    internal static class ReportingProgram
    {
        public static async Task<int> RunAsync(string[] args, Func<string, string?> env)
        {
            try
            {
                switch (args.FirstOrDefault())
                {
                    case "workflow-report" when args.Length == 3:
                        return WorkflowReport.Generate(args[1], args[2], env);
                    case "generate":
                        using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                        {
                            return await TrxReport.GenerateAsync(ReportOptions.Parse(args[1..]), env, client);
                        }
                    case "publish" when args.Length == 2:
                        using (var client = CreateClient(TimeSpan.FromSeconds(15)))
                        {
                            await PagesPublisher.PublishAsync(args[1], env, client);
                        }
                        return 0;
                    case "telegram" when args.Length == 1:
                        using (var client = CreateClient(TimeSpan.FromSeconds(20)))
                        {
                            await Telegram.SendAsync(env, client);
                        }
                        return 0;
                    case "telegram" when args is ["telegram", "--dry-run"]:
                        Console.WriteLine(await Telegram.PreviewAsync(env));
                        return 0;
                    default:
                        throw new ReportingException("Usage: generate [--results PATH] [--output PATH] [--groups GROUP ...] | publish HTML | telegram [--dry-run]");
                }
            }
            catch (ReportingException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 1;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("The reporting command could not read or write its files.");
                return 1;
            }
        }

        private static HttpClient CreateClient(TimeSpan timeout) =>
            new(new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = timeout,
                MaxResponseContentBufferSize = 1_000_001
            };
    }

    internal sealed class ReportingException(string message) : Exception(message);
}
