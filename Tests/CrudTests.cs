using System.Text.Json;
using NUnit.Framework;
using TestProject.TestData;
using static Microsoft.Playwright.Assertions;

namespace TestProject.Tests;

[TestFixture]
public class CrudTests : ApiTestBase
{
    private int postId;

    [SetUp]
    public async Task PrepareOwnedPostAsync()
    {
        postId = 0;
        var method = TestContext.CurrentContext.Test.MethodName;
        if (method is nameof(Read_ShouldGetAllPosts) or nameof(Read_ShouldGetPostById) or
            nameof(Update_ShouldUpdateExistingPost) or nameof(Patch_ShouldPartiallyUpdatePost) or
            nameof(Delete_ShouldDeletePost) or nameof(Filtering_ShouldFilterPostsByStatus) or
            nameof(Pagination_ShouldRespectPerPage))
        {
            var response = await Posts.CreateAsync(PostData.ForCreate());
            try
            {
                await Expect(response).ToBeOKAsync();
                postId = (await JsonOf(response)).GetProperty("id").GetInt32();
            }
            finally { await response.DisposeAsync(); }
        }
    }
 
    [Test]
    public async Task Create_ShouldCreateNewPost()
    {
        var postData = PostData.ForCreate();
 
        var response = await Posts.CreateAsync(postData);
 
        await Expect(response).ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(201));
        var body = await JsonOf(response);
        postId = body.GetProperty("id").GetInt32();
 
        Assert.That(body.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.CreatedTitle));
        Assert.That(body.GetProperty("status").GetString(), Is.EqualTo("publish"));
        TestContext.WriteLine($"Created post ID: {postId}");
    }
 
    [Test]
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
 
    [Test]
    public async Task Read_ShouldGetPostById()
    {
 
        var response = await AnonymousPosts.GetByIdAsync(postId);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.Multiple(() =>
        {
            Assert.That(post.GetProperty("id").GetInt32(), Is.EqualTo(postId));
            Assert.That(post.TryGetProperty("title", out _), Is.True);
            Assert.That(post.TryGetProperty("content", out _), Is.True);
            Assert.That(post.TryGetProperty("date", out _), Is.True);
        });
    }
 
    [Test]
    public async Task Update_ShouldUpdateExistingPost()
    {
 
        var updateData = PostData.ForUpdate();
 
        var response = await Posts.UpdateAsync(postId, updateData);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.That(post.GetProperty("id").GetInt32(), Is.EqualTo(postId));
        Assert.That(post.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.UpdatedTitle));
        Assert.That(post.GetProperty("content").GetProperty("rendered").GetString(), Does.Contain("updated"));
    }
 
    [Test]
    public async Task Patch_ShouldPartiallyUpdatePost()
    {
 
        var patchData = PostData.ForPatch();
        var response = await Posts.PatchAsync(postId, patchData);
 
        await Expect(response).ToBeOKAsync();
        var post = await JsonOf(response);
        Assert.That(post.GetProperty("title").GetProperty("rendered").GetString(), Is.EqualTo(PostData.PatchedTitle));
    }
 
    [Test]
    public async Task Delete_ShouldDeletePost()
    {
 
        var response = await Posts.DeleteAsync(postId);
 
        await Expect(response).ToBeOKAsync();
        var body = await JsonOf(response);
        Assert.That(body.GetProperty("deleted").GetBoolean(), Is.True);
 
        var getResponse = await AnonymousPosts.GetByIdAsync(postId);
        await Expect(getResponse).Not.ToBeOKAsync();
        Assert.That(getResponse.Status, Is.EqualTo(404));
    }
 
    [Test]
    public async Task Error_ShouldReturn404ForNonExistentPost()
    {
        var response = await AnonymousPosts.GetByIdAsync(999999);
 
        await Expect(response).Not.ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(404));
        var body = await JsonOf(response);
        Assert.That(body.TryGetProperty("code", out _), Is.True);
    }
 
    [Test]
    public async Task Error_ShouldReturn401ForUnauthorizedCreate()
    {
        var response = await AnonymousPosts.CreateAsync(PostData.ForUnauthorizedCreate());
 
        await Expect(response).Not.ToBeOKAsync();
        Assert.That(response.Status, Is.EqualTo(401));
    }
 
    [Test]
    public async Task Filtering_ShouldFilterPostsByStatus()
    {
        var response = await AnonymousPosts.GetByStatusAsync("publish");
 
        await Expect(response).ToBeOKAsync();
        var posts = await JsonOf(response);
        foreach (var post in posts.EnumerateArray())
            Assert.That(post.GetProperty("status").GetString(), Is.EqualTo("publish"));
    }
 
    [Test]
    public async Task Pagination_ShouldRespectPerPage()
    {
        const int perPage = 5;
        var response = await AnonymousPosts.GetWithPageSizeAsync(perPage);
 
        await Expect(response).ToBeOKAsync();
        var posts = await JsonOf(response);
        Assert.That(posts.GetArrayLength(), Is.LessThanOrEqualTo(perPage));
    }
 
}
