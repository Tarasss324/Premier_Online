using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.TestData;

namespace TestProject.Tests;

[TestFixture, Category("Unit")]
public sealed class OwnedPostRegistryTests
{
    [Test]
    public async Task CleanupTouchesOnlyTrackedUniqueIdsAsync()
    {
        var registry = new OwnedPostRegistry();
        registry.Track(11); registry.Track(11); registry.Track(22);
        var deleted = new List<int>();
        var failures = await registry.CleanupAsync(id => { deleted.Add(id); return Task.FromResult(200); });
        Assert.That(deleted, Is.EquivalentTo(new[] { 11, 22 }));
        Assert.That(failures, Is.Empty);
        Assert.That(await registry.CleanupAsync(_ => throw new AssertionException("Already removed IDs must not be touched.")), Is.Empty);
    }

    [TestCase(200), TestCase(204), TestCase(404)]
    public async Task SuccessfulOrAlreadyDeletedPostIsReleasedAsync(int status)
    {
        var registry = new OwnedPostRegistry(); registry.Track(12);
        Assert.That(await registry.CleanupAsync(_ => Task.FromResult(status)), Is.Empty);
        await registry.CleanupAsync(_ => throw new AssertionException("Cleanup must be idempotent."));
    }

    [Test]
    public async Task FailedDeleteRetainsOnlyFailedIdsAndContinuesAsync()
    {
        var registry = new OwnedPostRegistry(); registry.Track(1); registry.Track(2);
        var failed = await registry.CleanupAsync(id => Task.FromResult(id == 1 ? 500 : 200));
        Assert.That(failed, Is.EqualTo(new[] { 1 }));
        var remaining = new List<int>();
        await registry.CleanupAsync(id => { remaining.Add(id); return Task.FromResult(200); });
        Assert.That(remaining, Is.EqualTo(new[] { 1 }));
    }

    [TestCase(false), TestCase(true)]
    public async Task NetworkFailureDoesNotPreventOtherOwnedCleanupAsync(bool sanitized)
    {
        var registry = new OwnedPostRegistry(); registry.Track(1); registry.Track(2);
        var called = new List<int>();
        var failed = await registry.CleanupAsync(id =>
        {
            called.Add(id);
            if (id == 1)
            {
                if (sanitized) throw new InvalidOperationException("Sanitized API transport failure.");
                throw new PlaywrightException("Synthetic failure; must not escape as a raw payload.");
            }
            return Task.FromResult(200);
        });
        Assert.That(called, Is.EquivalentTo(new[] { 1, 2 }));
        Assert.That(failed, Is.EqualTo(new[] { 1 }));
    }

    [Test]
    public async Task ExplicitlyDeletedPostIsNotDeletedAgainAsync()
    {
        var registry = new OwnedPostRegistry(); registry.Track(3); registry.MarkDeleted(3);
        Assert.That(await registry.CleanupAsync(_ => throw new AssertionException("Already deleted.")), Is.Empty);
    }

    [TestCase(0), TestCase(-1)]
    public void InvalidIdCannotEnterOwnedSet(int id) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new OwnedPostRegistry().Track(id));
}
