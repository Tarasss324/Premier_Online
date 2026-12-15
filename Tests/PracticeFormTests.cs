using System.Globalization;
using Allure.Net.Commons;
using Allure.NUnit;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using TestProject.Action;
using TestProject.Pages;
using TestProject.TestData;

namespace TestProject.Tests;

[TestFixture]
[Category("UI")]
[Category("DemoQA")]
[AllureNUnit]
public class PracticeFormTests : PageTest
{
    private PracticeFormPage Practice { get; set; } = null!;

    public override BrowserNewContextOptions ContextOptions() => new()
    {
        ViewportSize = new() { Width = 1280, Height = 900 },
        Locale = "en-US"
    };

    [SetUp]
    public async Task OpenPracticeFormAsync()
    {
        var click = new Clicker(Page, TestLogger.For<Clicker>());
        Practice = new PracticeFormPage(Page, click);
        await AllureApi.Step("Open the DemoQA practice form", () => Practice.OpenAsync());
    }

    [Test]
    public async Task SubmissionWithAllFieldsShowsEnteredData()
    {
        var data = new PracticeFormData
        {
            Email = "taras.tester@example.com",
            DateOfBirth = new DateOnly(1995, 5, 15),
            Subjects = ["Maths", "English"],
            Hobbies = ["Sports", "Reading"],
            Address = "123 Test Street, Kyiv",
            State = "NCR",
            City = "Delhi"
        };
        await AllureApi.Step("Fill all fields and upload a test picture", async () =>
        {
            await Practice.FillAsync(data);
            await Practice.UploadPictureAsync(new FilePayload
            {
                Name = "student.png",
                MimeType = "image/png",
                Buffer = Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aG1kAAAAASUVORK5CYII=")
            });
        });
        await AllureApi.Step("Submit the practice form", () => Practice.SubmitAsync());
        await AllureApi.Step("Verify every value in the submission result", async () =>
        {
            await Expect(Practice.Form.ResultDialog).ToBeVisibleAsync();
            await VerifyRequiredResultAsync(data);
            foreach (var (label, value) in new[]
            {
                ("Student Email", data.Email),
                ("Date of Birth", "15 May,1995"),
                ("Subjects", "Maths, English"),
                ("Hobbies", "Sports, Reading"),
                ("Picture", "student.png"),
                ("Address", data.Address),
                ("State and City", "NCR Delhi")
            })
            {
                await Expect(Practice.Form.ResultValue(label)).ToHaveTextAsync(value);
            }

            await AttachScreenshotAsync("Practice form submission result");
        });
    }

    [Test]
    [Explicit("Known DemoQA defect: Close leaves the result dialog open. Run separately to reproduce.")]
    public async Task ClosingSubmissionResultResetsForm()
    {
        Page.PageError += (_, message) => TestContext.Progress.WriteLine($"DemoQA page error: {message}");
        await Practice.FillAsync(new PracticeFormData());
        await Practice.SubmitAsync();
        await Expect(Practice.Form.ResultDialog).ToBeVisibleAsync();

        await Practice.CloseResultAsync();

        await Expect(Practice.Form.ResultDialog).ToBeHiddenAsync();
        await Expect(Practice.Form.FirstName).ToBeEmptyAsync();
        await Expect(Practice.Form.LastName).ToBeEmptyAsync();
        await Expect(Practice.Form.Mobile).ToBeEmptyAsync();
    }

    [TestCase("Male")]
    [TestCase("Female")]
    [TestCase("Other")]
    public async Task SubmissionWithOnlyRequiredFieldsSucceeds(string gender)
    {
        var data = new PracticeFormData { Gender = gender };
        var defaultDate = await Practice.Form.DateOfBirth.InputValueAsync();
        await Practice.FillAsync(data);
        await Practice.SubmitAsync();

        await Expect(Practice.Form.ResultDialog).ToBeVisibleAsync();
        await VerifyRequiredResultAsync(data);
        var expectedDate = DateOnly.ParseExact(defaultDate, "dd MMM yyyy", CultureInfo.InvariantCulture)
            .ToString("dd MMMM,yyyy", CultureInfo.InvariantCulture);
        await Expect(Practice.Form.ResultValue("Date of Birth")).ToHaveTextAsync(expectedDate);
        foreach (var label in new[] { "Student Email", "Subjects", "Hobbies", "Picture", "Address", "State and City" })
        {
            await Expect(Practice.Form.ResultValue(label)).ToBeEmptyAsync();
        }
    }

    [TestCase("FirstName")]
    [TestCase("LastName")]
    [TestCase("Gender")]
    [TestCase("Mobile")]
    public async Task SubmissionWithoutRequiredFieldIsRejected(string field)
    {
        var valid = new PracticeFormData();
        var (data, missingField) = field switch
        {
            "FirstName" => (valid with { FirstName = "" }, Practice.Form.FirstName),
            "LastName" => (valid with { LastName = "" }, Practice.Form.LastName),
            "Gender" => (valid with { Gender = "" }, Practice.Form.GenderInput),
            "Mobile" => (valid with { Mobile = "" }, Practice.Form.Mobile),
            _ => throw new ArgumentOutOfRangeException(nameof(field))
        };
        await Practice.FillAsync(data);
        await Practice.SubmitAsync();

        await ExpectRejectedAsync();
        await Expect(Practice.Form.InvalidField(missingField)).ToHaveCountAsync(1);
    }

    [TestCase("invalid-email")]
    [TestCase("student@")]
    [TestCase("student@example")]
    public async Task SubmissionWithInvalidEmailIsRejected(string email)
    {
        await Practice.FillAsync(new PracticeFormData { Email = email });
        await Practice.SubmitAsync();

        await ExpectRejectedAsync();
        await Expect(Practice.Form.Email).ToHaveValueAsync(email);
        await Expect(Practice.Form.InvalidField(Practice.Form.Email)).ToHaveCountAsync(1);
    }

    [TestCase("123456789")]
    [TestCase("abcdefghij")]
    [TestCase("12345abcde")]
    public async Task SubmissionWithInvalidMobileIsRejected(string mobile)
    {
        await Practice.FillAsync(new PracticeFormData { Mobile = mobile });
        await Practice.SubmitAsync();

        await ExpectRejectedAsync();
        await Expect(Practice.Form.Mobile).ToHaveValueAsync(mobile);
        await Expect(Practice.Form.InvalidField(Practice.Form.Mobile)).ToHaveCountAsync(1);
    }

    [Test]
    public async Task CityIsEnabledAfterSelectingState()
    {
        await Expect(Practice.Form.CityInput).ToBeDisabledAsync();
        await Practice.SelectStateAsync("NCR");
        await Expect(Practice.Form.CityInput).ToBeEnabledAsync();
    }

    private async Task VerifyRequiredResultAsync(PracticeFormData data)
    {
        await Expect(Practice.Form.ResultValue("Student Name")).ToHaveTextAsync($"{data.FirstName} {data.LastName}");
        await Expect(Practice.Form.ResultValue("Gender")).ToHaveTextAsync(data.Gender);
        await Expect(Practice.Form.ResultValue("Mobile")).ToHaveTextAsync(data.Mobile);
    }

    private async Task ExpectRejectedAsync()
    {
        // Wait for the submit handler before asserting that no result dialog opened.
        await Expect(Practice.Form.Root).ToContainClassAsync("was-validated");
        await Expect(Practice.Form.InvalidFields).Not.ToHaveCountAsync(0);
        await Expect(Practice.Form.ResultDialog).ToBeHiddenAsync();
    }

    private async Task AttachScreenshotAsync(string name)
    {
        var screenshot = await Page.ScreenshotAsync(new()
        {
            FullPage = true,
            Animations = ScreenshotAnimations.Disabled,
            Timeout = 10_000
        });
        AllureApi.AddAttachment(name, "image/png", screenshot, ".png");
    }

    [TearDown]
    public async Task AttachFailureScreenshotAsync()
    {
        if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed)
        {
            return;
        }

        try
        {
            await AttachScreenshotAsync("Practice form failure");
        }
        catch (Exception exception)
        {
            TestContext.Progress.WriteLine($"Could not attach failure screenshot: {exception.Message}");
        }
    }
}
