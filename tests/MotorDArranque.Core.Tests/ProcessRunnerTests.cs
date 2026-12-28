using System.Diagnostics;
using MotorDArranque.Core.Processes;
using MotorDArranque.Core.Tests.TestSupport;

namespace MotorDArranque.Core.Tests;

public class ProcessRunnerTests
{
    private readonly ProcessRunner _runner = new();

    [Fact]
    public async Task RunAsync_CapturesStdoutStderrAndExitCode()
    {
        using var script = new TempScript(
            "@echo off\n" +
            "echo hello from stdout\n" +
            "echo hello from stderr 1>&2\n");

        ProcessRunResult result = await RunScriptAsync(script);

        Assert.True(result.Started);
        Assert.True(result.Succeeded);
        Assert.Equal(0, result.ExitCode);
        Assert.False(result.Cancelled);
        Assert.False(result.TimedOut);
        Assert.Null(result.StartFailureMessage);
        Assert.Contains("hello from stdout", result.StandardOutput);
        Assert.Contains("hello from stderr", result.StandardError);
        Assert.DoesNotContain("hello from stderr", result.StandardOutput);
        Assert.DoesNotContain("hello from stdout", result.StandardError);
    }

    [Fact]
    public async Task RunAsync_NonZeroExit_ReturnsResultWithoutThrowing()
    {
        using var script = new TempScript("@echo off\necho failing 1>&2\nexit /b 42\n");

        ProcessRunResult result = await RunScriptAsync(script);

        Assert.True(result.Started);
        Assert.False(result.Succeeded);
        Assert.Equal(42, result.ExitCode);
        Assert.False(result.TimedOut);
        Assert.False(result.Cancelled);
        Assert.Contains("failing", result.StandardError);
    }

    [Fact]
    public async Task RunAsync_HeavyInterleavedStdoutAndStderr_DoesNotDeadlock()
    {
        const int lineCount = 5000;
        using var script = new TempScript(
            "@echo off\n" +
            $"for /L %%i in (1,1,{lineCount}) do (\n" +
            "  echo out %%i\n" +
            "  echo err %%i 1>&2\n" +
            ")\n");

        ProcessRunResult result = await RunScriptAsync(script, timeout: null).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.True(result.Succeeded);
        Assert.Equal(lineCount, CountLines(result.StandardOutput));
        Assert.Equal(lineCount, CountLines(result.StandardError));
        Assert.Contains("out 1\r\n", result.StandardOutput);
        Assert.Contains($"out {lineCount}", result.StandardOutput);
        Assert.Contains($"err {lineCount}", result.StandardError);
    }

    [Fact]
    public async Task RunAsync_ArgumentsWithSpaces_ArePreservedAsSeparateArguments()
    {
        using var script = new TempScript("@echo off\necho [%~1] [%~2]\n");
        var request = new ProcessRunRequest
        {
            FileName = TempScript.CommandInterpreter,
            Arguments = ["/d", "/c", script.Path, "hello world", "second argument"],
        };

        ProcessRunResult result = await _runner.RunAsync(request);

        Assert.True(result.Succeeded);
        Assert.Equal("[hello world] [second argument]", result.StandardOutput.Trim());
    }

    [Fact]
    public async Task RunAsync_MissingExecutable_ReturnsStartedFalse()
    {
        var request = new ProcessRunRequest
        {
            FileName = $"mda-missing-executable-{Guid.NewGuid():N}",
            Arguments = [],
        };

        ProcessRunResult result = await _runner.RunAsync(request);

        Assert.False(result.Started);
        Assert.False(result.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(result.StartFailureMessage));
        Assert.Equal(string.Empty, result.StandardOutput);
        Assert.Equal(string.Empty, result.StandardError);
    }

    [Fact]
    public async Task RunAsync_Cancellation_KillsProcessTreeAndReturnsCancelled()
    {
        using var script = new TempScript("@echo off\nping -n 30 127.0.0.1 >nul\n");
        using var cts = new CancellationTokenSource();
        var stopwatch = Stopwatch.StartNew();

        Task<ProcessRunResult> runTask = RunScriptAsync(script, timeout: null, cts.Token);
        await Task.Delay(300);
        cts.Cancel();
        ProcessRunResult result = await runTask.WaitAsync(TimeSpan.FromSeconds(15));
        stopwatch.Stop();

        Assert.True(result.Started);
        Assert.True(result.Cancelled);
        Assert.False(result.TimedOut);
        Assert.False(result.Succeeded);
        // The script's ping child would keep the output pipes open for ~30 s if the tree had not been killed.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Cancellation took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task RunAsync_PreCancelledToken_KillsProcessAndReturnsCancelled()
    {
        using var script = new TempScript("@echo off\nping -n 30 127.0.0.1 >nul\n");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var stopwatch = Stopwatch.StartNew();

        Task<ProcessRunResult> runTask = RunScriptAsync(script, timeout: null, cts.Token);
        ProcessRunResult result = await runTask.WaitAsync(TimeSpan.FromSeconds(15));
        stopwatch.Stop();

        Assert.True(result.Started);
        Assert.True(result.Cancelled);
        Assert.False(result.TimedOut);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Cancellation took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task RunAsync_Timeout_KillsProcessTreeAndReturnsTimedOut()
    {
        using var script = new TempScript("@echo off\nping -n 30 127.0.0.1 >nul\n");
        var stopwatch = Stopwatch.StartNew();

        ProcessRunResult result = await RunScriptAsync(script, TimeSpan.FromMilliseconds(400))
            .WaitAsync(TimeSpan.FromSeconds(15));
        stopwatch.Stop();

        Assert.True(result.Started);
        Assert.True(result.TimedOut);
        Assert.False(result.Cancelled);
        Assert.False(result.Succeeded);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Timeout took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task RunAsync_InvalidArguments_Throw()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _runner.RunAsync(null!));
        await Assert.ThrowsAsync<ArgumentException>(() => _runner.RunAsync(new ProcessRunRequest { FileName = "  " }));
    }

    private Task<ProcessRunResult> RunScriptAsync(
        TempScript script,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var request = new ProcessRunRequest
        {
            FileName = TempScript.CommandInterpreter,
            Arguments = ["/d", "/c", script.Path],
            Timeout = timeout,
        };

        return _runner.RunAsync(request, cancellationToken);
    }

    private static int CountLines(string text)
        => text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
}
