using System.Diagnostics;
using NUnit.Framework;
using TestProject.TestData;
using static Microsoft.Playwright.Assertions;

namespace TestProject.Tests;

[TestFixture]
public class PerformanceTests : ApiTestBase
{
    private static async Task<(T Result, long Ms)> Measure<T>(Func<Task<T>> action)
    {
        var sw = Stopwatch.StartNew();
        var result = await action();
        sw.Stop();
        return (result, sw.ElapsedMilliseconds);
    }
 
    private async Task<int> CreatePostAsync(object data)
    {
        var response = await Posts.CreateAsync(data);
        await Expect(response).ToBeOKAsync();
        return (await JsonOf(response)).GetProperty("id").GetInt32();
    }
 
    [Test]
    public async Task GetAllPosts_ShouldRespondInAcceptableTime()
    {
        var (response, ms) = await Measure(() => AnonymousPosts.GetAllAsync());
 
        await Expect(response).ToBeOKAsync();
        TestContext.WriteLine($"GET all posts response time: {ms}ms");
        Assert.That(ms, Is.LessThan(2000));
        if (ms > 1000) TestContext.WriteLine($"Warning: response time {ms}ms exceeds 1 second");
    }
 
    [Test]
    public async Task GetSinglePost_ShouldRespondInAcceptableTime()
    {
        var id = await CreatePostAsync(PostData.ForCreate());
        var (response, ms) = await Measure(() => AnonymousPosts.GetByIdAsync(id));
        await Expect(response).ToBeOKAsync();
 
        TestContext.WriteLine($"GET single post response time: {ms}ms");
        Assert.That(ms, Is.LessThan(1500));
        if (ms > 800) TestContext.WriteLine($"Warning: single post response time {ms}ms exceeds 800ms");
    }
 
    [Test]
    public async Task PostCreate_ShouldRespondInAcceptableTime()
    {
        var (response, ms) = await Measure(() => Posts.CreateAsync(PostData.ForPerformanceCreate()));
 
        await Expect(response).ToBeOKAsync();
        TestContext.WriteLine($"POST create post response time: {ms}ms");
        Assert.That(ms, Is.LessThan(3000));
 
        await Posts.DeleteAsync((await JsonOf(response)).GetProperty("id").GetInt32());
    }
 
    [Test]
    public async Task PutUpdate_ShouldRespondInAcceptableTime()
    {
        var id = await CreatePostAsync(PostData.DraftForUpdate());
        try
        {
            var (response, ms) = await Measure(() => Posts.UpdateAsync(id, PostData.ForPerformanceUpdate()));
 
            await Expect(response).ToBeOKAsync();
            TestContext.WriteLine($"PUT update post response time: {ms}ms");
            Assert.That(ms, Is.LessThan(3000));
        }
        finally
        {
            await Posts.DeleteAsync(id);
        }
    }
 
    [Test]
    public async Task Delete_ShouldRespondInAcceptableTime()
    {
        var id = await CreatePostAsync(PostData.DraftForDelete());
 
        var (response, ms) = await Measure(() => Posts.DeleteAsync(id));
 
        await Expect(response).ToBeOKAsync();
        TestContext.WriteLine($"DELETE post response time: {ms}ms");
        Assert.That(ms, Is.LessThan(2000));
    }
 
    [Test]
    public async Task ConcurrentGets_AverageResponseTime()
    {
        const int count = 5;
 
        var tasks = Enumerable.Range(0, count)
            .Select(_ => Measure(() => AnonymousPosts.GetAllAsync()))
            .ToArray();
        var results = await Task.WhenAll(tasks);
 
        foreach (var r in results)
            await Expect(r.Result).ToBeOKAsync();
 
        var times = results.Select(r => r.Ms).ToArray();
        var avg = times.Average();
 
        TestContext.WriteLine("Concurrent requests stats:");
        TestContext.WriteLine($"  - Average: {avg:F2}ms");
        TestContext.WriteLine($"  - Min: {times.Min()}ms");
        TestContext.WriteLine($"  - Max: {times.Max()}ms");
        TestContext.WriteLine($"  - All times: {string.Join(", ", times)}ms");
 
        Assert.That(avg, Is.LessThan(2500));
    }
 
    [Test]
    public async Task SequentialLoad_Performance()
    {
        const int count = 10;
        var times = new List<long>();
        var total = Stopwatch.StartNew();
 
        for (var i = 0; i < count; i++)
        {
            var (response, ms) = await Measure(() => AnonymousPosts.GetWithPageSizeAsync(5));
            await Expect(response).ToBeOKAsync();
            times.Add(ms);
        }
 
        total.Stop();
        var avg = times.Average();
 
        TestContext.WriteLine($"Sequential load test ({count} requests):");
        TestContext.WriteLine($"  - Total time: {total.ElapsedMilliseconds}ms");
        TestContext.WriteLine($"  - Average per request: {avg:F2}ms");
        TestContext.WriteLine($"  - Requests per second: {count / total.Elapsed.TotalSeconds:F2}");
 
        Assert.That(avg, Is.LessThan(2000));
    }
 
    [Test]
    public async Task ResponseTime_ByPaginationSize()
    {
        var sizes = new[] { 1, 5, 10, 20, 50 };
        var results = new List<(int Size, long Ms)>();
 
        foreach (var size in sizes)
        {
            var (response, ms) = await Measure(() => AnonymousPosts.GetWithPageSizeAsync(size));
            await Expect(response).ToBeOKAsync();
            results.Add((size, ms));
        }
 
        TestContext.WriteLine("Response time by page size:");
        foreach (var r in results)
            TestContext.WriteLine($"  - {r.Size} posts: {r.Ms}ms");
 
        foreach (var r in results)
            Assert.That(r.Ms, Is.LessThan(3000));
    }
}
