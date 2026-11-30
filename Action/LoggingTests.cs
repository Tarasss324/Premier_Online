using Microsoft.Extensions.Logging;
 
namespace TestProject.Action;
 
public static class TestLogger
{
    private static readonly ILoggerFactory Factory = LoggerFactory.Create(builder =>
        builder
            .SetMinimumLevel(LogLevel.Debug)
            .AddSimpleConsole(o =>
            {
                o.SingleLine = true;
                o.TimestampFormat = "HH:mm:ss.fff ";
            }));
 
    public static ILogger<T> For<T>() => Factory.CreateLogger<T>();
}