namespace TestProject.Config;

// Finmore is a separate, fixed demo target, like the existing DemoQA suite.
// Do not fall back to Premier Online .env files or its credentials.
internal static class FinmoreTestConfig
{
    internal static string Url => SiteCatalog.FixedUri("Finmore").AbsoluteUri;
    internal static bool AllowAuthOperations =>
        string.Equals(Environment.GetEnvironmentVariable("FINMORE_ALLOW_AUTH_OPERATIONS"),
            "true", StringComparison.OrdinalIgnoreCase);

    internal static (string Email, string Password)? Account
    {
        get
        {
            var email = Environment.GetEnvironmentVariable("FINMORE_USER_EMAIL");
            var password = Environment.GetEnvironmentVariable("FINMORE_USER_PASSWORD");
            if (string.IsNullOrEmpty(email) && string.IsNullOrEmpty(password)) return null;
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
                throw new InvalidOperationException(
                    "Set both FINMORE_USER_EMAIL and FINMORE_USER_PASSWORD for an approved synthetic profile.");
            return (email, password);
        }
    }

    // An operator-provided, guaranteed-absent address in the controlled fixture.
    internal static string? AbsentEmail => Environment.GetEnvironmentVariable("FINMORE_ABSENT_EMAIL");
}
