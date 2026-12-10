using System.Text.Json;
using NUnit.Framework;
using TestProject.TestData;
using static Microsoft.Playwright.Assertions;

namespace TestProject.Tests;

[TestFixture]
[Order(1)]
public class CrudTests : ApiTestBase
{
    private int _createdPostId;
 
    [Test, Order(1)]
    public async Task Create_ShouldCreateNewPost()
    {
        var postData = PostData.ForCreate();
 
        var response = await Posts.CreateAsync(postData);
 
        await Expect(response).ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(201));
        var body = await JsonOf(response);
        _createdPostId = body.GetProperty("id").GetInt32();
 
        Assert.That(body.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.CreatedTitle));
        Assert.That(body.GetProperty("status").GetString(), Is.EqualTo("publish"));
        TestContext.WriteLine($"Created post ID: {_createdPostId}");
    }
 
    [Test, Order(2)]
    public async Task Read_ShouldGetAllPosts()
    {
        var response = await AnonymousPosts.GetAllAsync();
 
        await Expect(response).ToBeOKAsync();
        var posts = await JsonOf(response);
        Assert.That(posts.ValueKind, Is.EqualTo(JsonValueKind.Array));
        Assert.That(posts.GetArrayLength(), Is.GreaterThan(0));
 
        var first = posts[0];
        Assert.Multiple(() =>
        {
            Assert.That(first.TryGetProperty("id", out _), Is.True);
            Assert.That(first.TryGetProperty("title", out _), Is.True);
            Assert.That(first.TryGetProperty("content", out _), Is.True);
        });
    }
 
    [Test, Order(3)]
    public async Task Read_ShouldGetPostById()
    {
        Assume.That(_createdPostId, Is.Not.Zero, "No post created");
 
        var response = await AnonymousPosts.GetByIdAsync(_createdPostId);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.Multiple(() =>
        {
            Assert.That(post.GetProperty("id").GetInt32(), Is.EqualTo(_createdPostId));
            Assert.That(post.TryGetProperty("title", out _), Is.True);
            Assert.That(post.TryGetProperty("content", out _), Is.True);
            Assert.That(post.TryGetProperty("date", out _), Is.True);
        });
    }
 
    [Test, Order(4)]
    public async Task Update_ShouldUpdateExistingPost()
    {
        Assume.That(_createdPostId, Is.Not.Zero, "No post created to update");
 
        var updateData = PostData.ForUpdate();
 
        var response = await Posts.UpdateAsync(_createdPostId, updateData);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.That(post.GetProperty("id").GetInt32(), Is.EqualTo(_createdPostId));
        Assert.That(post.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.UpdatedTitle));
        Assert.That(post.GetProperty("content").GetProperty("rendered").GetString(), Does.Contain("updated"));
    }
 
    [Test, Order(5)]
    public async Task Patch_ShouldPartiallyUpdatePost()
    {
        Assume.That(_createdPostId, Is.Not.Zero, "No post created to patch");
 
        var patchData = PostData.ForPatch();
        var response = await Posts.PatchAsync(_createdPostId, patchData);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.That(post.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.PatchedTitle));
    }
 
    [Test, Order(6)]
    public async Task Delete_ShouldDeletePost()
    {
        Assume.That(_createdPostId, Is.Not.Zero, "No post created to delete");
 
        var response = await Posts.DeleteAsync(_createdPostId);
 
        await Expect(response).ToBeOKAsync();
        var body = await JsonOf(response);
        Assert.That(body.GetProperty("deleted").GetBoolean(), Is.True);
 
        var getResponse = await AnonymousPosts.GetByIdAsync(_createdPostId);
        await Expect(getResponse).Not.ToBeOKAsync();
        Assert.That(getResponse.Status, Is.EqualTo(404));
    }
 
    [Test, Order(7)]
    public async Task Error_ShouldReturn404ForNonExistentPost()
    {
        var response = await AnonymousPosts.GetByIdAsync(999999);
 
        await Expect(response).Not.ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(404));
        var body = await JsonOf(response);
        Assert.That(body.TryGetProperty("code", out _), Is.True);
    }
 
    [Test, Order(8)]
    public async Task Error_ShouldReturn401ForUnauthorizedCreate()
    {
        var response = await AnonymousPosts.CreateAsync(PostData.ForUnauthorizedCreate());
 
        await Expect(response).Not.ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(401));
    }
 
    [Test, Order(9)]
    public async Task Filtering_ShouldFilterPostsByStatus()
    {
        var response = await AnonymousPosts.GetByStatusAsync("publish");
 
        await Expect(response).ToBeOKAsync();
        var posts = await JsonOf(response);
        foreach (var post in posts.EnumerateArray())
            Assert.That(post.GetProperty("status").GetString(), Is.EqualTo("publish"));
    }
 
    [Test, Order(10)]
    public async Task Pagination_ShouldRespectPerPage()
    {
        const int perPage = 5;
        var response = await AnonymousPosts.GetWithPageSizeAsync(perPage);
 
        await Expect(response).ToBeOKAsync();
        var posts = await JsonOf(response);
        Assert.That(posts.GetArrayLength(), Is.LessThanOrEqualTo(perPage));
    }
 
    [OneTimeTearDown]
    public async Task Cleanup()
    {
        // Safety net in case the DELETE test did not run or failed
        if (_createdPostId != 0)
            await Posts.DeleteAsync(_createdPostId);
    }
}
