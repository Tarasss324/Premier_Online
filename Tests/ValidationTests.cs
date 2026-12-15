using System.Net;
using NUnit.Framework;
using TestProject.TestData;
using static Microsoft.Playwright.Assertions;

namespace TestProject.Tests;

[TestFixture]
[Order(2)]
public class ValidationTests : ApiTestBase
{
    [Test]
    public async Task ShouldReturnErrorForInvalidStatus()
    {
        // The original test only logged the response; here we assert something meaningful.
        // WordPress allows posts without a title, so an invalid enum value is a reliable validation check.
        var response = await Posts.CreateAsync(PostData.WithInvalidStatus());
 
        await Expect(response).Not.ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(400));
        var body = await JsonOf(response);
        Assert.That(body.GetProperty("code").GetString(), Is.EqualTo("rest_invalid_param"));
        TestContext.WriteLine($"Validation response: {body}");
    }
 
    [Test]
    public async Task ShouldHandleSpecialCharactersInTitle()
    {
        var data = PostData.WithSpecialCharacters();
 
        var response = await Posts.CreateAsync(data);
        await Expect(response).ToBeOKAsync();
 
        var post = await JsonOf(response);
        var id = post.GetProperty("id").GetInt32();
 
        try
        {
            var title = post.GetProperty("title");
            var rendered = WebUtility.HtmlDecode(title.GetProperty("rendered").GetString())
                ?.Replace('“', '"').Replace('”', '"');
            Assert.Multiple(() =>
            {
                Assert.That(title.GetProperty("raw").GetString(), Is.EqualTo(PostData.SpecialCharactersTitle));
                Assert.That(rendered, Is.EqualTo(PostData.SpecialCharactersTitle));
            });
        }
        finally
        {
            await Posts.DeleteAsync(id);
        }
    }
}
