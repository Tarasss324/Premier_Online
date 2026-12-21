using System.Globalization;
using static Microsoft.Playwright.Assertions;
using Microsoft.Playwright;
using TestProject.Action;
using TestProject.Components;
using TestProject.Config;
using TestProject.TestData;

namespace TestProject.Pages;

public sealed class PracticeFormPage(IPage page, Clicker click)
{
    public static string Url => SiteCatalog.FixedUri("DemoQA").AbsoluteUri;
    public PracticeFormComponent Form { get; } = new(page);

    public async Task OpenAsync()
    {
        await page.GotoAsync(Url, new() { WaitUntil = WaitUntilState.DOMContentLoaded });
        await click.ShouldBeVisibleAsync(Form.Heading, "Student registration heading");
        await click.ShouldBeVisibleAsync(Form.FirstName, "First name");
        await click.ShouldBeVisibleAsync(Form.SubmitButton, "Submit button");
    }

    public async Task FillAsync(PracticeFormData data)
    {
        await click.FillAsync(Form.FirstName, data.FirstName, "First name");
        await click.FillAsync(Form.LastName, data.LastName, "Last name");
        await click.FillAsync(Form.Email, data.Email, "Email");
        if (!string.IsNullOrEmpty(data.Gender))
        {
            await click.ClickAsync(Form.GenderLabel(data.Gender), $"Gender: {data.Gender}");
        }

        await click.FillAsync(Form.Mobile, data.Mobile, "Mobile");
        if (data.DateOfBirth is { } date)
        {
            await SelectDateOfBirthAsync(date);
        }

        foreach (var subject in data.Subjects)
        {
            await click.FillAsync(Form.Subjects, subject, "Subject search");
            await click.ClickAsync(Form.Option(Form.Root, subject), $"Subject: {subject}");
        }

        foreach (var hobby in data.Hobbies)
        {
            await click.ClickAsync(Form.HobbyLabel(hobby), $"Hobby: {hobby}");
        }

        await click.FillAsync(Form.Address, data.Address, "Current address");
        if (data.State is not null)
        {
            await SelectStateAsync(data.State);
        }

        if (data.City is not null)
        {
            await click.ClickAsync(Form.City, "City dropdown");
            await click.ClickAsync(Form.Option(Form.City, data.City), $"City: {data.City}");
        }
    }

    public async Task SelectDateOfBirthAsync(DateOnly date)
    {
        await click.ClickAsync(Form.DateOfBirth, "Date of birth calendar");
        // Native selects and file uploads use their dedicated Playwright APIs.
        await Form.YearSelect.SelectOptionAsync(date.Year.ToString(CultureInfo.InvariantCulture));
        await Form.MonthSelect.SelectOptionAsync((date.Month - 1).ToString(CultureInfo.InvariantCulture));
        await click.ClickAsync(Form.Day(date.Day), $"Birth day: {date:yyyy-MM-dd}");
        // Datepicker asynchronously restores focus after a day is selected. Starting
        // Subjects before that restoration loses its query when the date input steals focus.
        await Expect(Form.Calendar).ToBeHiddenAsync();
        await Expect(Form.DateOfBirth).ToBeFocusedAsync();
    }

    public async Task SelectStateAsync(string state)
    {
        await click.ClickAsync(Form.State, "State dropdown");
        await click.ClickAsync(Form.Option(Form.State, state), $"State: {state}");
    }

    public Task UploadPictureAsync(FilePayload picture) => Form.Picture.SetInputFilesAsync(picture);
    public Task SubmitAsync() => click.ClickAsync(Form.SubmitButton, "Submit practice form");
    public Task CloseResultAsync() => click.ClickAsync(Form.CloseButton, "Close submission result");
}
