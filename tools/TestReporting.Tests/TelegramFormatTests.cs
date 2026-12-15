using System.Xml.Linq;
using NUnit.Framework;

namespace TestReporting.Tests;

public sealed class TelegramFormatTests
{
    [Test]
    public void PerfectRunShowsTrophyAndTenGreenBlocks()
    {
        var message = Format(new(10, 0, 0, 0, 0, 0, 10));
        Assert.That(message.Text, Does.Contain("🟢 PASSED").And.Contain("🏆 <b>100% SUCCESS RATE</b>")
            .And.Contain("🟩🟩🟩🟩🟩🟩🟩🟩🟩🟩").And.Not.Contain("Failed Tests").And.Not.Contain("Broken Tests")
            .And.Not.Contain("Динаміка запусків").And.Contain("🧪 <b>10</b> Total tests"));
    }

    [TestCase(99, 1, 0, 0, 0, 100, "🟩🟩🟩🟩🟩🟩🟩🟩🟩🟥")]
    [TestCase(99, 0, 0, 1, 0, 100, "🟩🟩🟩🟩🟩🟩🟩🟩🟩🟧")]
    [TestCase(60, 20, 10, 10, 0, 100, "🟩🟩🟩🟩🟩🟩🟥🟥🟦🟧")]
    [TestCase(80, 10, 0, 0, 10, 100, "🟩🟩🟩🟩🟩🟩🟩🟩🟥⬜")]
    [TestCase(5, 2, 2, 0, 0, 9, "🟩🟩🟩🟩🟩🟩🟥🟥🟦🟦")]
    public void AllocatesTenBlocksByLargestRemainder(int passed, int failed, int skipped, int broken,
        int notExecuted, int total, string expected)
    {
        var stats = new RunStatistics(passed, failed, skipped, broken, notExecuted, 0, total);
        Assert.That(TelegramFormat.ProgressBar(stats), Is.EqualTo(expected));
    }

    [Test]
    public void FailedListShowsAtMostFiveAndCountsTheRemainder()
    {
        var failures = Enumerable.Range(1, 7).Select(index => new ProblemTest($"Test{index}", "AssertionException")).ToArray();
        var message = Format(new(33, 7, 0, 0, 0, 0, 40), failures: failures);
        Assert.That(message.Text, Does.Contain("🔴 FAILED").And.Contain("Failed Tests (7)").And.Contain("01. <b>Test1</b>")
            .And.Contain("05. <b>Test5</b>").And.Not.Contain("Test6").And.Contain("Ще 2 невдалих тестів…")
            .And.Contain("<code>AssertionException</code>").And.Contain("82.5% SUCCESS RATE"));
    }

    [TestCase(0, 0, 8, 0, 0, "🟡 WARNING")]
    [TestCase(7, 0, 1, 0, 0, "🟡 WARNING")]
    [TestCase(7, 0, 0, 0, 1, "🟡 WARNING")]
    [TestCase(7, 0, 0, 1, 0, "🟠 BROKEN")]
    [TestCase(6, 1, 0, 1, 0, "🔴 FAILED")]
    public void CalculatesStatusFromAllSupportedResults(int passed, int failed, int skipped, int broken, int notExecuted, string expected)
    {
        var message = Format(new(passed, failed, skipped, broken, notExecuted, 0, 8),
            broken: [new("Setup", "InvalidOperationException")]);
        Assert.That(message.Text, Does.Contain(expected));
        Assert.That(message.Text.Contains("Broken Tests (1)"), Is.EqualTo(broken == 1));
        Assert.That(message.Text.Contains("Not Executed"), Is.EqualTo(notExecuted == 1));
    }

    [Test]
    public void InvalidCountsAreInfrastructureFailureAndHaveNoStatistics()
    {
        var invalid = new RunStatistics(8, 1, 0, 0, 0, 0, 10);
        var message = Format(invalid);
        Assert.That(TelegramFormat.ProgressBar(invalid), Is.Empty);
        Assert.That(message.Text, Does.Contain("🟠 BROKEN").And.Not.Contain("SUCCESS RATE").And.Not.Contain("Total tests"));
    }

    [Test]
    public void ValidZeroResultsAreNotAnInfrastructureError()
    {
        var message = Format(new(0, 0, 0, 0, 0, 0, 0));
        Assert.That(message.Text, Does.Contain("⚪ NO TESTS").And.Contain("🧪 <b>0</b> Total tests").And.Not.Contain("SUCCESS RATE"));
    }

    [TestCase(72, 36, 8, 171, "📈 +8 в.п.", "🟢 Passed ↑ 4", "🟢 Failed ↓ 3", "🟢 Duration ↓ 17s")]
    [TestCase(84, 42, 3, 108, "📉 -4 в.п.", "🔴 Passed ↓ 2", "🔴 Failed ↑ 2", "🔴 Duration ↑ 46s")]
    [TestCase(80, 40, 5, 154, "⚪ → 0 в.п.", "⚪ Passed → 0", "⚪ Failed → 0", "⚪ Duration → 0s")]
    public void ShowsImprovedRegressedAndUnchangedHistory(double rate, int passed, int failed, double duration,
        string rateChange, string passedChange, string failedChange, string durationChange)
    {
        var previous = new RunBaseline("match", rate, passed, failed, duration, "chromium");
        var message = Format(new(40, 5, 5, 0, 0, 0, 50), previous: previous);
        Assert.That(message.Text, Does.Contain(rateChange).And.Contain(passedChange).And.Contain(failedChange).And.Contain(durationChange));
        Assert.That(message.Text, Does.Contain("15.12.2026 · 18:42").And.Contain("Browser — <code>Chromium</code>")
            .And.Contain("Environment — Ubuntu").And.Contain("Duration — 2m 34s"));
    }

    [Test]
    public void KeepsMarkupWellFormedWhenNamesExceedTelegramLength()
    {
        var longName = "<item> " + string.Concat(Enumerable.Repeat("&\"🟩", 4096));
        var items = Enumerable.Repeat(new ProblemTest(longName, "TimeoutException"), 5).ToArray();
        var message = Format(new(0, 5, 0, 5, 0, 0, 10), failures: items, broken: items);
        Assert.That(message.Text.Length, Is.LessThanOrEqualTo(4096));
        Assert.That(message.Text, Does.Contain("…").And.Contain("&lt;item&gt;").And.Not.Contain("<item>"));
        Assert.DoesNotThrow(() => XDocument.Parse("<root>" + message.Text + "</root>"));
    }

    private static TelegramMessage Format(RunStatistics stats, ProblemTest[]? failures = null,
        ProblemTest[]? broken = null, RunBaseline? previous = null)
    {
        var run = new RunNotification(stats, false, new DateTimeOffset(2026, 12, 15, 16, 42, 0, TimeSpan.Zero),
            154, "chromium", "Ubuntu", ["premier"], failures ?? [], broken ?? [], previous);
        return TelegramFormat.Build(run, _ => null);
    }
}
