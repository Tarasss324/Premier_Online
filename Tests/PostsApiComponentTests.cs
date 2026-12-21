using System.Reflection;
using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.Components;

namespace TestProject.Tests;

[TestFixture, Category("Unit")]
public sealed class PostsApiComponentTests
{
    [TestCase(true), TestCase(false)]
    public void RequestFailureDoesNotExposeHeadersOrBodies(bool timeout)
    {
        var request = DispatchProxy.Create<IAPIRequestContext, FailingRequest>();
        ((FailingRequest)(object)request).Timeout = timeout;
        var component = new PostsApiComponent(request);
        var failure = Assert.ThrowsAsync<InvalidOperationException>(async () => await component.GetByIdAsync(42));
        Assert.That(failure!.ToString(), Does.Not.Contain("synthetic-private-token"));
        Assert.That(failure.InnerException, Is.Null);
        Assert.That(failure.Message, Does.Contain(timeout ? "TimeoutException" : "PlaywrightException"));
    }

    public class FailingRequest : DispatchProxy
    {
        public bool Timeout { get; set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name == "GetAsync"
            ? Task.FromException<IAPIResponse>(Timeout
                ? new TimeoutException("Authorization: Basic synthetic-private-token")
                : new PlaywrightException("Authorization: Basic synthetic-private-token"))
            : throw new AssertionException("Unexpected API operation.");
    }
}
