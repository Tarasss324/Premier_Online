using Microsoft.Playwright;

namespace TestProject.Components;

public sealed class PracticeFormComponent(IPage page)
{
    internal ILocator Root => page.Locator("#userForm");
    internal ILocator Heading => page.GetByRole(AriaRole.Heading,
        new() { Name = "Student Registration Form", Exact = true });
    internal ILocator FirstName => Root.Locator("#firstName");
    internal ILocator LastName => Root.Locator("#lastName");
    internal ILocator Email => Root.Locator("#userEmail");
    internal ILocator Mobile => Root.Locator("#userNumber");
    internal ILocator DateOfBirth => Root.Locator("#dateOfBirthInput");
    internal ILocator Subjects => Root.Locator("#subjectsInput");
    internal ILocator Picture => Root.Locator("#uploadPicture");
    internal ILocator Address => Root.Locator("#currentAddress");
    internal ILocator State => Root.Locator("#state");
    internal ILocator City => Root.Locator("#city");
    internal ILocator CityInput => City.Locator("input");
    internal ILocator SubmitButton => Root.GetByRole(AriaRole.Button,
        new() { Name = "Submit", Exact = true });
    internal ILocator InvalidFields => Root.Locator("input:invalid");
    internal ILocator GenderInput => Root.Locator("#gender-radio-1");
    internal ILocator Calendar => page.Locator(".react-datepicker");
    internal ILocator MonthSelect => Calendar.Locator(".react-datepicker__month-select");
    internal ILocator YearSelect => Calendar.Locator(".react-datepicker__year-select");
    internal ILocator ResultDialog => page.GetByRole(AriaRole.Dialog,
        new() { Name = "Thanks for submitting the form", Exact = true });
    internal ILocator CloseButton => ResultDialog.GetByRole(AriaRole.Button,
        new() { Name = "Close", Exact = true });

    // The styled radio/checkbox inputs are selected through their visible labels.
    internal ILocator GenderLabel(string gender) => Root.Locator("#genterWrapper")
        .Locator("label").Filter(new() { HasTextRegex = ExactText(gender) });

    internal ILocator HobbyLabel(string hobby) => Root.Locator("#hobbiesWrapper")
        .Locator("label").Filter(new() { HasTextRegex = ExactText(hobby) });

    internal ILocator Option(ILocator scope, string name) => scope.GetByRole(AriaRole.Option,
        new() { Name = name, Exact = true });

    internal ILocator Day(int day) => Calendar.Locator(
        $".react-datepicker__day--{day:000}:not(.react-datepicker__day--outside-month)");

    internal ILocator InvalidField(ILocator field) => field.And(InvalidFields);

    internal ILocator InvalidField(string label) => ResultDialog.GetByRole(AriaRole.Row)
        .Filter(new() { Has = page.GetByRole(AriaRole.Cell, new() { Name = label, Exact = true }) })
        .GetByRole(AriaRole.Cell).Nth(1);

    private static System.Text.RegularExpressions.Regex ExactText(string value) =>
        new($"^{System.Text.RegularExpressions.Regex.Escape(value)}$");

    internal ILocator ResultValue(string label)
    {
        throw new NotImplementedException();
    }
}
