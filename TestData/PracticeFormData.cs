namespace TestProject.TestData;

public sealed record PracticeFormData
{
    public string FirstName { get; init; } = "Taras";
    public string LastName { get; init; } = "Tester";
    public string Gender { get; init; } = "Male";
    public string Mobile { get; init; } = "0971234567";
    public string Email { get; init; } = "";
    public DateOnly? DateOfBirth { get; init; }
    public IReadOnlyList<string> Subjects { get; init; } = [];
    public IReadOnlyList<string> Hobbies { get; init; } = [];
    public string Address { get; init; } = "";
    public string? State { get; init; }
    public string? City { get; init; }
}
