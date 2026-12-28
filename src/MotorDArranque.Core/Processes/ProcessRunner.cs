using System.ComponentModel;
using System.Diagnostics;

namespace MotorDArranque.Core.Processes;

/// <summary>
/// Default <see cref="IProcessRunner"/> over <see cref="Process"/>.
/// </summary>
/// <remarks>
/// Design points:
/// <list type="bullet">
/// <item><description>Arguments go through <see cref="ProcessStartInfo.ArgumentList"/>; no shell or string
/// concatenation is involved.</description></item>
/// <item><description>Standard input is redirected and closed immediately so child tools that try to prompt
/// observe EOF instead of blocking on an invisible console.</description></item>
/// <item><description>Standard output and standard error are drained concurrently while the process runs,
/// which prevents pipe-buffer deadlocks on verbose children.</description></item>
/// <item><description>On timeout or cancellation the whole process tree is killed (<c>Kill(entireProcessTree: true)</c>),
/// so grandchildren holding the output pipes open cannot keep the call waiting.</description></item>
/// <item><description>Non-zero exit codes, start failures, timeouts and cancellation are all reported in the
/// returned <see cref="ProcessRunResult"/>; only invalid arguments throw.</description></item>
/// </list>
/// </remarks>
public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.FileName))
        {
            throw new ArgumentException("A file name is required.", nameof(request));
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = request.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (string argument in request.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrEmpty(request.WorkingDirectory))
        {
            startInfo.WorkingDirectory = request.WorkingDirectory;
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return StartFailed("The process did not start.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            return StartFailed(ex.Message);
        }

        try
        {
            process.StandardInput.Close();
        }
        catch (InvalidOperationException)
        {
            // The child already exited; nothing to close.
        }

        // Start draining both pipes before waiting so a full pipe buffer can never block the child.
        Task<string> standardOutputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> standardErrorTask = process.StandardError.ReadToEndAsync();

        using var timeoutSource = new CancellationTokenSource();
        if (request.Timeout is { } timeout && timeout != Timeout.InfiniteTimeSpan)
        {
            timeoutSource.CancelAfter(timeout);
        }

        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        bool timedOut = false;
        bool cancelled = false;
        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                KillTree(process);

                // Wait (bounded) for the tree to be torn down before reading the remaining output.
                await Task.WhenAny(process.WaitForExitAsync(CancellationToken.None), Task.Delay(TimeSpan.FromSeconds(5)))
                    .ConfigureAwait(false);

                if (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                }
                else
                {
                    timedOut = true;
                }
            }
        }

        string standardOutput = await AwaitOutputAsync(standardOutputTask).ConfigureAwait(false);
        string standardError = await AwaitOutputAsync(standardErrorTask).ConfigureAwait(false);

        int exitCode = 0;
        if (process.HasExited)
        {
            try
            {
                exitCode = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                exitCode = -1;
            }
        }

        return new ProcessRunResult
        {
            Started = true,
            ExitCode = exitCode,
            StandardOutput = standardOutput,
            StandardError = standardError,
            TimedOut = timedOut,
            Cancelled = cancelled,
        };
    }

    private static ProcessRunResult StartFailed(string message) => new()
    {
        Started = false,
        StartFailureMessage = message,
    };

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process exited between the check and the kill, or the platform refused; nothing more to do.
        }
    }

    private static async Task<string> AwaitOutputAsync(Task<string> outputTask)
    {
        try
        {
            return await outputTask.ConfigureAwait(false);
        }
        catch (IOException)
        {
            return string.Empty;
        }
        catch (ObjectDisposedException)
        {
            return string.Empty;
        }
    }
}
