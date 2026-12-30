using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Utils;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Runs the full Core inventory request (export + available versions) while a Spectre progress task shows
/// the packages being resolved.
/// </summary>
/// <remarks>
/// <para>
/// Extracted from <see cref="InventoryScreen"/> so the inventory screen and the package builder share one
/// load path. Core stays headless (D0a): it reports <see cref="ToolProgress"/>; rendering that progress is
/// this class's job, and Core's tool-oriented English message is only logged — the TUI owns the wording
/// (D0b).
/// </para>
/// <para>
/// The operator's active radio filter decides how much catalog work the load does (see
/// <see cref="CreateInventoryOptions"/>): "installed by WinGet/Store" resolves available versions only for
/// the packages proven to be installed by WinGet/Store — the same set that view then shows — instead of
/// every exported package, which is what made a 9-package view pay for ~116 <c>winget show</c> calls. The
/// load still returns the complete snapshot, so the view filter stays a presentation concern and the cache
/// keeps every package.
/// </para>
/// <para>
/// The load runs inside an <see cref="OperationScope"/>: Ctrl+C or "q" cancels it (Core kills the running
/// winget child and throws <see cref="OperationCanceledException"/>), so no partial snapshot is returned
/// and the caller writes nothing to the cache. The progress descriptions stay clean (what is being fetched,
/// then the counted lookup); the cancel hint is rendered as its own line underneath the progress through
/// <see cref="WithCancelHintBelow"/>, and disappears with the progress when the load ends.
/// </para>
/// </remarks>
public sealed class InventoryLoader(
    ISoftwareTool softwareTool,
    ILogger<InventoryLoader> logger,
    InventoryViewOptions viewOptions,
    OperationCanceller canceller)
{
    /// <summary>
    /// Description of the first (indeterminate) progress task: says what is being fetched. The cancel hint
    /// is not part of the label — it renders on its own line below the progress (see
    /// <see cref="WithCancelHintBelow"/>).
    /// </summary>
    internal static string InitialProgressLabel => "A obter a lista de programas instalados...";

    /// <summary>
    /// Maps the operator's radio filter to the Core inventory request. "Installed by WinGet/Store" narrows the
    /// catalog lookups to the proven packages (<see cref="SoftwareInventoryOptions.ResolveOnlyInstalledByWingetOrStore"/>);
    /// "Managed by WinGet/Store" resolves every exported package, exactly as before. The "só com actualizações
    /// disponíveis" toggle never changes the scope: the available versions are what tell us an update exists.
    /// </summary>
    internal static SoftwareInventoryOptions CreateInventoryOptions(InventoryFilterMode mode) => new()
    {
        ResolveAvailableVersions = true,
        ResolveOnlyInstalledByWingetOrStore = mode == InventoryFilterMode.InstalledByWingetOrStore,
    };

    /// <summary>
    /// The Core request for the filter that is active right now: reads the shared per-session
    /// <see cref="InventoryViewOptions"/> on every call, so the operator's latest radio choice decides the
    /// lookup scope of the next load.
    /// </summary>
    internal SoftwareInventoryOptions CurrentOptions() => CreateInventoryOptions(viewOptions.Mode);

    /// <summary>
    /// Label for the counted progress task, naming the lookup scope so the wait states what is being
    /// checked. The cancel hint is not appended here; it renders on its own line below the progress.
    /// </summary>
    internal static string ProgressLabel(bool scopedLookup, int completed, int total) => scopedLookup
        ? $"A verificar actualizações dos pacotes instalados por WinGet/Loja... ({completed}/{total})"
        : $"A verificar actualizações... ({completed}/{total})";

    /// <summary>
    /// Progress render hook: keeps the task rows as they are and adds the cancel hint as its own line
    /// underneath them while a task is still running. Once every task finished it returns the progress
    /// renderable untouched, so the hint disappears with the progress instead of lingering as a separate
    /// line. The hint text goes through <see cref="Markup.Escape"/> like every other markup literal.
    /// </summary>
    internal static IRenderable WithCancelHintBelow(IRenderable progress, IReadOnlyList<ProgressTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(tasks);

        if (tasks.All(task => task.IsFinished))
        {
            return progress;
        }

        return new Rows(
            progress,
            new Markup($"[grey]{Markup.Escape(OperationCanceller.CancelHint)}[/]"));
    }

    /// <summary>
    /// Runs <see cref="ISoftwareTool.GetInventoryAsync"/> with available-version resolution enabled, scoped by
    /// the active view filter, and an indeterminate progress task that turns into a counted one once Core
    /// reports a total (the total is Core's lookup scope, not the export size). Cancellation (Ctrl+C / "q")
    /// propagates as <see cref="OperationCanceledException"/> and produces no snapshot.
    /// </summary>
    public async Task<OperationResult<SoftwareState>> LoadFullAsync(CancellationToken cancellationToken = default)
    {
        // Read the mode once per load: the radio can change while the operator sits in the menu, and the
        // request must reflect the filter the list will be shown with.
        SoftwareInventoryOptions inventoryOptions = CurrentOptions();
        bool scopedLookup = inventoryOptions.ResolveOnlyInstalledByWingetOrStore;
        OperationResult<SoftwareState>? result = null;

        logger.LogInformation(
            "Inventory: loading with lookup scope {Scope} (mode {Mode}).",
            scopedLookup ? "installed by WinGet/Store only" : "every exported package",
            viewOptions.Mode);

        await AnsiConsole.Progress()
            .AutoClear(false)
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new SpinnerColumn())
            .UseRenderHook(WithCancelHintBelow)
            .StartAsync(async context =>
            {
                ProgressTask task = context.AddTask(
                    Markup.Escape(InitialProgressLabel),
                    autoStart: true,
                    maxValue: 1);
                task.IsIndeterminate = true;

                var progress = new InlineProgress<ToolProgress>(report => ApplyProgress(task, report, scopedLookup));
                await using OperationScope scope = canceller.Begin(cancellationToken);
                result = await softwareTool.GetInventoryAsync(inventoryOptions, progress, scope.Token);

                task.StopTask();
            });

        return result ?? OperationResult<SoftwareState>.Failure(
            OperationErrorCode.Unknown,
            "The inventory request did not produce a result.");
    }

    private void ApplyProgress(ProgressTask task, ToolProgress report, bool scopedLookup)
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
            task.Description = Markup.Escape(ProgressLabel(scopedLookup, report.Completed ?? 0, report.Total.Value));
        }
    }
}
