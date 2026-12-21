using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.Playwright;
using NUnit.Framework;
using TestProject.Action;

namespace TestProject.Tests;

[TestFixture, Category("Unit")]
public sealed class ClickerTests
{
    [TestCase(true, false), TestCase(false, false), TestCase(true, true), TestCase(false, true)]
    public void InputFailureSanitizesSensitiveCallLogWithoutAdditionalUiActions(bool sensitive, bool type)
    {
        var locator = DispatchProxy.Create<ILocator, FailingLocator>();
        var logger = new RecordingLogger();
        var clicker = new Clicker(DispatchProxy.Create<IPage, FailingLocator>(), logger);
        var error = Assert.CatchAsync<Exception>(async () =>
        {
            if (type) await clicker.TypeAsync(locator, "synthetic-private-value", "Input", isSensitive: sensitive);
            else await clicker.FillAsync(locator, "synthetic-private-value", "Input", isSensitive: sensitive);
        });
        // The proxy rejects double clicks and nested pre-fill assertions.
        if (sensitive)
        {
            Assert.That(error, Is.TypeOf<InvalidOperationException>());
            Assert.That(error!.ToString(), Does.Not.Contain("synthetic-private-value"));
            Assert.That(string.Join('\n', logger.Messages), Does.Not.Contain("synthetic-private-value"));
            Assert.That(error.InnerException, Is.Null);
        }
        else Assert.That(error, Is.TypeOf<PlaywrightException>());
    }

    public class FailingLocator : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
        {
            "FocusAsync" => Task.CompletedTask,
            "FillAsync" or "PressSequentiallyAsync" => Task.FromException(new PlaywrightException("Call log: input synthetic-private-value")),
            _ => throw new AssertionException("Unexpected UI operation: " + method?.Name)
        };
    }

    private sealed class RecordingLogger : ILogger
    {
        internal List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Messages.Add(formatter(state, exception) + exception);
    }
}
