using System.Security.Cryptography;

namespace TestProject.TestData;

internal sealed record RegistrationData(string FirstName, string LastName, string Email, string Password)
{
    private const string EmailPrefix = "qa";
    private const string EmailDomain = "mailinator.com";
    private const string UppercaseLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string LowercaseLetters = "abcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";

    private static readonly string[] FirstNames =
    [
        "Alice", "Amelia", "Benjamin", "Charlotte", "Daniel",
        "Eleanor", "Ethan", "Grace", "Henry", "Isabella",
        "James", "Lucas", "Mia", "Noah", "Olivia",
        "Samuel", "Sophia", "Thomas", "Victoria", "William"
    ];

    private static readonly string[] LastNames =
    [
        "Anderson", "Bennett", "Carter", "Collins", "Cooper",
        "Edwards", "Foster", "Harris", "Mitchell", "Morgan",
        "Parker", "Reed", "Roberts", "Smith", "Taylor",
        "Thomas", "Turner", "Walker", "White", "Wilson"
    ];

    public static RegistrationData Create()
    {
        var firstName = GenerateFirstName();
        var lastName = GenerateLastName();
 
        return new RegistrationData(
            firstName,
            lastName,
            GenerateEmail(firstName, lastName),
            GeneratePassword());
    }

    private static string GenerateFirstName() => Pick(FirstNames);

    private static string GenerateLastName() => Pick(LastNames);

    private static string GenerateEmail(string firstName, string lastName)
    {
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        return $"{EmailPrefix}.{firstName}.{lastName}.{uniqueSuffix}@{EmailDomain}".ToLowerInvariant();
    }

    private static string GeneratePassword()
    {
        var characters = new List<char>
        {
            Pick(UppercaseLetters),
            Pick(LowercaseLetters),
            Pick(Digits)
        };
        var allCharacters = UppercaseLetters + LowercaseLetters + Digits;
        for (var index = characters.Count; index < 8; index++)
        {
            characters.Add(Pick(allCharacters));
        }
 
        var passwordCharacters = characters.ToArray();
        RandomNumberGenerator.Shuffle(passwordCharacters.AsSpan());
        return new string(passwordCharacters);
    }

    private static T Pick<T>(IReadOnlyList<T> values) => values[RandomNumberGenerator.GetInt32(values.Count)];

    private static char Pick(string values) => values[RandomNumberGenerator.GetInt32(values.Length)];
}

