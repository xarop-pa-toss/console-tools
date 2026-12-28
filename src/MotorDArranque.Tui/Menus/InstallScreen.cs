using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>Local install flow: prompt for a package id, confirm it and install it through Core.</summary>
public sealed class InstallScreen(PackageOperations packageOperations, ILogger<InstallScreen> logger)
{
    /// <summary>Runs the install flow.</summary>
    public async Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        string id = AnsiConsole.Prompt(
            new TextPrompt<string>("[bold]Id do pacote a instalar[/] (ex.: [grey]Git.Git[/]):")
                .PromptStyle(Styles.Accent)
                .Validate(value => string.IsNullOrWhiteSpace(value)
                    ? ValidationResult.Error("Indique o id do pacote.")
                    : ValidationResult.Success()));

        string packageId = id.Trim();
        logger.LogInformation("Install: requested '{PackageId}'.", packageId);

        if (!AnsiConsole.Confirm($"Instalar [bold]{Markup.Escape(packageId)}[/]?"))
        {
            logger.LogInformation("Install: cancelled by the operator.");
            return UiResult.Nothing();
        }

        // A null Version lets the Core adapter pick the latest available version.
        var request = new SoftwarePackageRequest { Id = packageId };
        IReadOnlyList<ItemOutcome> outcomes = await packageOperations.RunAsync(
            SoftwareOperationKind.Install,
            [request],
            cancellationToken);

        return PackageOperations.Summarize(SoftwareOperationKind.Install, outcomes);
    }
}
