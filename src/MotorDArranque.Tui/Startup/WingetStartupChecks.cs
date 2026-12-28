using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Processes;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Startup;

/// <summary>
/// Startup gate: verifies that the raw <c>winget</c> CLI (decision D0c) can actually be started before any
/// menu opens, and offers the documented reinstall script when it cannot.
/// </summary>
/// <remarks>
/// The probe and the reinstall run through Core's <see cref="IProcessRunner"/>: output is captured, the
/// child gets no console window and no way to write into the terminal while Spectre owns it (D0b).
/// The old WGet.NET check, the WinGet self-update prompt and the elevated self-restart are gone. The
/// winget package itself now shows up in the inventory table like any other package (it is part of the
/// winget export), so an outdated App Installer is surfaced there instead of as a startup prompt.
/// </remarks>
public sealed class WingetStartupChecks(
    IProcessRunner processRunner,
    MenuHandler menuHandler,
    ILogger<WingetStartupChecks> logger)
{
    private const string WingetExecutable = "winget";
    private const string InstallScriptFile = "winget.msixbundle";

    /// <summary>
    /// Runs the startup checks. Returns <c>true</c> when the main menu may open; <c>false</c> when the app
    /// should stop (winget missing and not installed now).
    /// </summary>
    public async Task<bool> RunAsync(CancellationToken cancellationToken = default)
    {
        ProcessRunResult probe = await processRunner.RunAsync(
            new ProcessRunRequest
            {
                FileName = WingetExecutable,
                Arguments = ["--version"],
                Timeout = TimeSpan.FromSeconds(30),
            },
            cancellationToken);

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

        if (!AnsiConsole.Confirm("Instalar o WinGet agora?"))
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

        ProcessRunResult result = await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync("A instalar o WinGet...", _ => processRunner.RunAsync(request, cancellationToken));

        TryDeleteInstaller();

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
