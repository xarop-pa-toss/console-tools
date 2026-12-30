using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Processes;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Startup;

/// <summary>
/// Startup gate: verifies that the raw <c>winget</c> CLI (decision D0c) can actually be started before any
/// menu opens, and offers the documented reinstall script when it cannot.
/// </summary>
/// <remarks>
/// <para>
/// The probe and the reinstall run through Core's <see cref="IProcessRunner"/>: output is captured, the
/// child gets no console window and no way to write into the terminal while Spectre owns it (D0b).
/// The old WGet.NET check, the WinGet self-update prompt and the elevated self-restart are gone. The
/// winget package itself now shows up in the inventory table like any other package (it is part of the
/// winget export), so an outdated App Installer is surfaced there instead of as a startup prompt.
/// </para>
/// <para>
/// Both runs happen inside an <see cref="OperationScope"/>: Ctrl+C / "q" cancels the child process tree
/// (Core's process runner) and surfaces as <see cref="OperationCanceledException"/>; there is no menu yet,
/// so <c>Program.cs</c> treats a cancelled startup as a clean exit. The reinstall status line carries the
/// cancel hint.
/// </para>
/// <para>
/// The "Instalar o WinGet agora?" confirm goes through <see cref="UiPrompt"/>: Ctrl+C there cancels
/// startup — the same clean exit as cancelling the startup probe, with no message panel — while an explicit
/// "n" keeps the documented decline outcome. There is no previous menu to return to at startup.
/// </para>
/// </remarks>
public sealed class WingetStartupChecks(
    IProcessRunner processRunner,
    MenuHandler menuHandler,
    OperationCanceller canceller,
    ILogger<WingetStartupChecks> logger)
{
    private const string WingetExecutable = "winget";
    private const string InstallScriptFile = "winget.msixbundle";

    /// <summary>
    /// Runs the startup checks. Returns <c>true</c> when the main menu may open; <c>false</c> when the app
    /// should stop (winget missing and not installed now). Throws
    /// <see cref="OperationCanceledException"/> when the operator cancels a running startup operation.
    /// </summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
    {
        ProcessRunResult probe;
        await using (OperationScope scope = canceller.Begin(cancellationToken))
        {
            probe = await processRunner.RunAsync(
                new ProcessRunRequest
                {
                    FileName = WingetExecutable,
                    Arguments = ["--version"],
                    Timeout = TimeSpan.FromSeconds(30),
                },
                scope.Token);
        }

        if (probe.Cancelled)
        {
            throw new OperationCanceledException("Startup winget probe was cancelled.", cancellationToken);
        }

        logger.LogInformation(
            "winget probe: started={Started} exitCode={ExitCode} version='{Version}'",
            probe.Started,
            probe.ExitCode,
            probe.StandardOutput.Trim());

        if (probe.Succeeded)
        {
            return true;
        }

        menuHandler.Handle(new UiResult
        {
            Succeeded = false,
            Error = "WinGet não foi encontrado neste computador. É necessário instalá-lo para usar o Motor d'Arranque.",
            Pause = false,
        });

        bool? installNow = await UiPrompt.ConfirmOrCancelledAsync(canceller, "Instalar o WinGet agora?");
        if (installNow is null)
        {
            // Ctrl+C at the confirm cancels startup (Esc/back): there is no menu yet, so Program.cs exits
            // cleanly without a message panel — the same route as cancelling the startup probe.
            logger.LogInformation("Startup: WinGet install prompt cancelled by the operator.");
            throw new OperationCanceledException("Startup WinGet install prompt was cancelled.", cancellationToken);
        }

        if (installNow == false)
        {
            logger.LogWarning("winget is missing and the operator declined installation.");
            menuHandler.Handle(UiResult.Failure(
                "O Motor d'Arranque precisa do WinGet para funcionar. A terminar."));
            return false;
        }

        return await InstallWingetAsync(cancellationToken);
    }

    private async Task<bool> InstallWingetAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(AppPaths.AppDirectory);

        // Same script the old flow ran, but captured through Core's runner instead of a visible console.
        const string script =
            "$ErrorActionPreference = 'Stop'; " +
            "Invoke-WebRequest -Uri 'https://aka.ms/getwinget' -OutFile 'winget.msixbundle'; " +
            "Add-AppxPackage -Path 'winget.msixbundle'";

        var request = new ProcessRunRequest
        {
            FileName = "powershell.exe",
            Arguments = ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script],
            WorkingDirectory = AppPaths.AppDirectory,
            Timeout = TimeSpan.FromMinutes(10),
        };

        ProcessRunResult? result = null;
        await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync(
                Markup.Escape(OperationCanceller.WithHint("A instalar o WinGet...")),
                async _ =>
                {
                    await using OperationScope scope = canceller.Begin(cancellationToken);
                    result = await processRunner.RunAsync(request, scope.Token);
                });

        // Best-effort cleanup of the downloaded bundle, also when the install was cancelled.
        TryDeleteInstaller();

        if (result is null)
        {
            // The status callback did not produce a process result; treat it like a failed install.
            menuHandler.Handle(UiResult.Failure(
                "Não foi possível instalar o WinGet automaticamente. " +
                "Instale-o a partir de https://aka.ms/getwinget e volte a tentar."));
            return false;
        }

        if (result.Cancelled)
        {
            throw new OperationCanceledException("WinGet installation was cancelled.", cancellationToken);
        }

        logger.LogInformation(
            "winget install script: started={Started} exitCode={ExitCode} timedOut={TimedOut}",
            result.Started,
            result.ExitCode,
            result.TimedOut);

        if (result.Succeeded)
        {
            menuHandler.Handle(UiResult.Ok(
                "WinGet foi instalado. Feche e volte a abrir o Motor d'Arranque para continuar."));
            return false;
        }

        string detail = result.Started
            ? $"exit code {result.ExitCode}: {Truncate(result.StandardError.Trim(), 300)}"
            : result.StartFailureMessage ?? "unknown start failure";
        logger.LogError("winget installation failed: {Detail}", detail);

        menuHandler.Handle(UiResult.Failure(
            "Não foi possível instalar o WinGet automaticamente. " +
            "Instale-o a partir de https://aka.ms/getwinget e volte a tentar.",
            warning: $"Detalhe: {detail}"));
        return false;
    }

    private static void TryDeleteInstaller()
    {
        try
        {
            File.Delete(Path.Combine(AppPaths.AppDirectory, InstallScriptFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of the downloaded bundle; ignore.
        }
    }

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength), "...");
}
