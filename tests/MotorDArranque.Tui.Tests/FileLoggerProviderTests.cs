using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Logging;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

public class FileLoggerProviderTests
{
    [Fact]
    public void Log_WritesDatedFileInConfiguredDirectory_CreatingItOnDemand()
    {
        using var temp = new TempDirectory();
        string logDirectory = Path.Combine(temp.Path, "logs", "nested");
        var now = new DateTimeOffset(2026, 12, 28, 9, 30, 15, 250, TimeSpan.Zero);
        var provider = new FileLoggerProvider(logDirectory, () => now);
        ILogger logger = provider.CreateLogger("MotorDArranque.Tui.Menus.InventoryScreen");

        logger.LogInformation("Inventory: {Count} package(s).", 3);

        string file = provider.GetLogFilePath(now);
        Assert.Equal(Path.Combine(logDirectory, "motor-darranque-20261228.log"), file);
        Assert.True(File.Exists(file));

        string line = Assert.Single(File.ReadAllLines(file));
        Assert.StartsWith("2026-12-28 09:30:15.250 [INF] ", line);
        Assert.Contains("InventoryScreen: ", line);
        Assert.EndsWith("Inventory: 3 package(s).", line);
    }

    [Theory]
    [InlineData(LogLevel.Warning, "[WRN]")]
    [InlineData(LogLevel.Error, "[ERR]")]
    [InlineData(LogLevel.Critical, "[CRT]")]
    public void Log_TagsEachLevel(LogLevel level, string expectedTag)
    {
        using var temp = new TempDirectory();
        var now = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
        var provider = new FileLoggerProvider(temp.Path, () => now);
        ILogger logger = provider.CreateLogger("Category");

        logger.Log(level, "message");

        Assert.Contains(expectedTag, File.ReadAllText(provider.GetLogFilePath(now)));
    }

    [Fact]
    public void Log_AppendsExceptionDetail()
    {
        using var temp = new TempDirectory();
        var now = new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
        var provider = new FileLoggerProvider(temp.Path, () => now);
        ILogger logger = provider.CreateLogger("Category");

        logger.LogError(new InvalidOperationException("boom"), "Failed.");

        string text = File.ReadAllText(provider.GetLogFilePath(now));
        Assert.Contains("Failed.", text);
        Assert.Contains("System.InvalidOperationException: boom", text);
    }

    [Fact]
    public void Log_WritesToANewFileAfterMidnight()
    {
        using var temp = new TempDirectory();
        var clock = new DateTimeOffset(2026, 12, 28, 23, 59, 59, TimeSpan.Zero);
        var provider = new FileLoggerProvider(temp.Path, () => clock);
        ILogger logger = provider.CreateLogger("Day");

        logger.LogInformation("first");
        clock = clock.AddSeconds(2);
        logger.LogInformation("second");

        string firstDay = provider.GetLogFilePath(new DateTimeOffset(2026, 12, 28, 0, 0, 0, TimeSpan.Zero));
        string secondDay = provider.GetLogFilePath(new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero));

        Assert.Contains("first", File.ReadAllText(firstDay));
        Assert.DoesNotContain("second", File.ReadAllText(firstDay));
        Assert.Contains("second", File.ReadAllText(secondDay));
        Assert.DoesNotContain("first", File.ReadAllText(secondDay));
    }

    [Fact]
    public void Log_WhenSinkCannotBeWritten_DoesNotThrow()
    {
        using var temp = new TempDirectory();
        string blocker = Path.Combine(temp.Path, "not-a-directory");
        File.WriteAllText(blocker, "a file blocks the log directory path");
        var provider = new FileLoggerProvider(Path.Combine(blocker, "logs"));
        ILogger logger = provider.CreateLogger("Category");

        Exception? thrown = Record.Exception(() => logger.LogError("Should be swallowed by the sink."));

        Assert.Null(thrown);
    }

    [Fact]
    public void IsEnabled_IsTrueForRealLevels_AndFalseForNone()
    {
        using var temp = new TempDirectory();
        ILogger logger = new FileLoggerProvider(temp.Path).CreateLogger("Category");

        Assert.True(logger.IsEnabled(LogLevel.Information));
        Assert.True(logger.IsEnabled(LogLevel.Error));
        Assert.False(logger.IsEnabled(LogLevel.None));
    }
}
