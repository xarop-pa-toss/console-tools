using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Runs the full Core inventory request (export + available versions) while a Spectre progress task shows
/// the packages being resolved.
/// </summary>
/// <remarks>
/// Extracted from <see cref="InventoryScreen"/> so the inventory screen and the package builder share one
/// load path. Core stays headless (D0a): it reports <see cref="ToolProgress"/>; rendering that progress is
/// this class's job, and Core's tool-oriented English message is only logged — the TUI owns the wording
/// (D0b).
/// </remarks>
public sealed class InventoryLoader(ISoftwareTool softwareTool, ILogger<InventoryLoader> logger)
{
    /// <summary>
    /// Runs <see cref="ISoftwareTool.GetInventoryAsync"/> with available-version resolution enabled and an
    /// indeterminate progress task that turns into a counted one once Core reports a total.
    /// </summary>
    public async Task<OperationResult<SoftwareState>> LoadFullAsync(CancellationToken cancellationToken = default)
    {
        OperationResult<SoftwareState>? result = null;

        await AnsiConsole.Progress()
            .AutoClear(false)
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new SpinnerColumn())
            .StartAsync(async context =>
            {
                ProgressTask task = context.AddTask(
                    "A obter a lista de programas instalados...",
                    autoStart: true,
                    maxValue: 1);
                task.IsIndeterminate = true;

                var progress = new InlineProgress<ToolProgress>(report => ApplyProgress(task, report));
                result = await softwareTool.GetInventoryAsync(
                    new SoftwareInventoryOptions { ResolveAvailableVersions = true },
                    progress,
                    cancellationToken);

                task.StopTask();
            });

        return result ?? OperationResult<SoftwareState>.Failure(
            OperationErrorCode.Unknown,
            "The inventory request did not produce a result.");
    }

    private void ApplyProgress(ProgressTask task, ToolProgress report)
    {
        // Core's progress message is tool-oriented English; log it and render our own label + counts.
        // Core never writes to the console — rendering it is this method's job (D0a/D0b).
        logger.LogDebug(
            "Inventory progress: {Message} (package={PackageId} {Completed}/{Total})",
            report.Message,
            report.PackageId,
            report.Completed,
            report.Total);

        if (report.Total is > 0)
        {
            task.IsIndeterminate = false;
            task.MaxValue = report.Total.Value;
            task.Value = report.Completed ?? task.Value;
            task.Description = $"A verificar actualizações... ({report.Completed ?? 0}/{report.Total.Value})";
        }
    }
}
