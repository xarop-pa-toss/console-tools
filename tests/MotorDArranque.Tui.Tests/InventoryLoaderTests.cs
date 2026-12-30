using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Tests.TestSupport;
using Spectre.Console;
using Spectre.Console.Rendering;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the mapping between the operator's inventory filter and the Core lookup scope: the radio mode
/// decides how many packages a load asks winget about (the bug was that every load resolved all ~116 exported
/// packages even when the view only showed the ~9 proven ones).
/// </summary>
[Collection("AnsiConsole")]
public class InventoryLoaderTests
{
    /// <summary>
    /// Tool stub for tests that only inspect the request the loader builds: every operation throws, so an
    /// accidental winget call fails loudly instead of passing silently.
    /// </summary>
    private sealed class UnusedSoftwareTool : ISoftwareTool
    {
        public ToolDescriptor Descriptor => new() { Id = "stub" };

        public Task<OperationResult<SoftwareState>> GetInventoryAsync(
            SoftwareInventoryOptions? options = null,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never run an inventory.");

        public Task<OperationResult<SoftwareOperationResult>> InstallAsync(
            SoftwarePackageRequest request,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never install.");

        public Task<OperationResult<SoftwareOperationResult>> UninstallAsync(
            SoftwarePackageRequest request,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never uninstall.");

        public Task<OperationResult<SoftwareOperationResult>> UpgradeAsync(
            SoftwarePackageRequest request,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never upgrade.");

        public Task<OperationResult<PackageManifest>> ExportManifestAsync(
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never export a manifest.");

        public Task<OperationResult> ImportManifestAsync(
            PackageManifest manifest,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never import a manifest.");

        public Task<OperationResult<ToolOperationResult>> ExecuteAsync(
            OperationRequest request,
            IProgress<ToolProgress>? progress = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The loader tests never execute a tool operation.");
    }

    private static InventoryLoader CreateLoader(InventoryViewOptions viewOptions)
        => new(new UnusedSoftwareTool(), NullLogger<InventoryLoader>.Instance, viewOptions, TestCanceller.Quiet());

    // ---------------------------------------------------------------- mode → lookup scope

    [Fact]
    public void CreateInventoryOptions_InstalledByWingetOrStoreMode_ScopesLookupsToTheProvenPackages()
    {
        SoftwareInventoryOptions options = InventoryLoader.CreateInventoryOptions(InventoryFilterMode.InstalledByWingetOrStore);

        Assert.True(options.ResolveAvailableVersions);
        Assert.True(options.ResolveOnlyInstalledByWingetOrStore);
    }

    [Fact]
    public void CreateInventoryOptions_ManagedByWingetOrStoreMode_ResolvesEveryExportedPackage()
    {
        SoftwareInventoryOptions options = InventoryLoader.CreateInventoryOptions(InventoryFilterMode.ManagedByWingetOrStore);

        Assert.True(options.ResolveAvailableVersions);
        Assert.False(options.ResolveOnlyInstalledByWingetOrStore);
    }

    [Fact]
    public void CreateInventoryOptions_ChangesNothingButTheScope()
    {
        // The filter must not touch the rest of the request: no source allow-list (the snapshot stays
        // complete and cacheable) and Core's default concurrency.
        var defaults = new SoftwareInventoryOptions();

        foreach (InventoryFilterMode mode in Enum.GetValues<InventoryFilterMode>())
        {
            SoftwareInventoryOptions options = InventoryLoader.CreateInventoryOptions(mode);

            Assert.Null(options.Sources);
            Assert.Equal(defaults.MaxDegreeOfParallelism, options.MaxDegreeOfParallelism);
            Assert.True(options.ResolveAvailableVersions);
        }
    }

    [Fact]
    public void CurrentOptions_FollowsTheSharedViewOptionsMode()
    {
        var viewOptions = new InventoryViewOptions();
        InventoryLoader loader = CreateLoader(viewOptions);

        // Default mode is "installed by WinGet/Store": only the proven packages are looked up.
        Assert.True(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);

        viewOptions.Mode = InventoryFilterMode.ManagedByWingetOrStore;

        Assert.False(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);

        viewOptions.Mode = InventoryFilterMode.InstalledByWingetOrStore;

        Assert.True(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);
    }

    [Fact]
    public void CurrentOptions_IgnoresTheUpdatesOnlyToggle()
    {
        // The toggle refines what the table shows; available versions are what tells us an update exists,
        // so it must never narrow the lookups (that would hide the very data the toggle filters on).
        var viewOptions = new InventoryViewOptions { HasAvailableUpdatesOnly = true };
        InventoryLoader loader = CreateLoader(viewOptions);

        Assert.True(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);

        viewOptions.Mode = InventoryFilterMode.ManagedByWingetOrStore;

        Assert.False(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- progress wording

    [Fact]
    public void ProgressLabel_StatesTheScopedCountAndSaysWhatIsBeingCheckedWhenTheLookupIsScoped()
    {
        string label = InventoryLoader.ProgressLabel(scopedLookup: true, completed: 3, total: 9);

        // The cancel hint is not part of the label: it renders on its own line below the progress.
        Assert.Equal(
            "A verificar actualizações dos pacotes instalados por WinGet/Loja... (3/9)",
            label);
        Assert.DoesNotContain(OperationCanceller.CancelHint, label);
    }

    [Fact]
    public void ProgressLabel_KeepsTheOriginalWordingWhenEveryPackageIsLookedUp()
    {
        string label = InventoryLoader.ProgressLabel(scopedLookup: false, completed: 3, total: 9);

        Assert.Equal("A verificar actualizações... (3/9)", label);
        Assert.DoesNotContain(OperationCanceller.CancelHint, label);
    }

    [Fact]
    public void InitialProgressLabel_IsTheCleanDescriptionWithoutTheCancelHint()
    {
        Assert.Equal("A obter a lista de programas instalados...", InventoryLoader.InitialProgressLabel);
        Assert.DoesNotContain(OperationCanceller.CancelHint, InventoryLoader.InitialProgressLabel);
    }

    // ---------------------------------------------------------------- cancel hint below the progress line

    private static ProgressTask NewTask(string description)
        => new(0, description, maxValue: 1, autoStart: true, TimeProvider.System);

    [Fact]
    public void WithCancelHintBelow_PutsTheHintOnItsOwnLineUnderTheProgress()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        ProgressTask task = NewTask("A obter a lista de programas instalados...");

        IRenderable renderable = InventoryLoader.WithCancelHintBelow(
            new Markup("A obter a lista de programas instalados..."),
            [task]);
        console.Write(renderable);

        string[] lines = console.Output.Replace("\r\n", "\n").Split('\n');
        Assert.Equal("A obter a lista de programas instalados...", lines[0].Trim());
        Assert.Equal(OperationCanceller.CancelHint, lines[1].Trim());
    }

    [Fact]
    public void WithCancelHintBelow_DropsTheHintOnceEveryTaskFinished()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        ProgressTask task = NewTask("A obter a lista de programas instalados...");
        task.StopTask();

        IRenderable renderable = InventoryLoader.WithCancelHintBelow(
            new Markup("A obter a lista de programas instalados..."),
            [task]);
        console.Write(renderable);

        Assert.DoesNotContain(OperationCanceller.CancelHint, console.Output);
    }

    [Fact]
    public async Task LoadFullAsync_RendersTheHintBelowEachPhaseAndDropsItWithTheProgress()
    {
        using var host = new TestConsoleHost();
        var viewOptions = new InventoryViewOptions { Mode = InventoryFilterMode.ManagedByWingetOrStore };
        var tool = new FakeSoftwareTool
        {
            InventoryHandler = async (_, progress, cancellationToken) =>
            {
                progress?.Report(new ToolProgress { Message = "export" });
                await Task.Delay(400, cancellationToken); // let the live progress render at least once
                progress?.Report(new ToolProgress
                {
                    Message = "lookup",
                    PackageId = "Git.Git",
                    Completed = 1,
                    Total = 2,
                });
                await Task.Delay(400, cancellationToken);
                return OperationResult<SoftwareState>.Success(new SoftwareState
                {
                    ToolId = "fake",
                    CapturedAt = DateTimeOffset.UtcNow,
                });
            },
        };
        var loader = new InventoryLoader(tool, NullLogger<InventoryLoader>.Instance, viewOptions, TestCanceller.Quiet());

        OperationResult<SoftwareState> result = await loader.LoadFullAsync();

        Assert.True(result.IsSuccess);
        string output = host.Console.Output;
        string[] lines = output.Replace("\r\n", "\n").Split('\n');

        // Initial (indeterminate) phase: clean description line, hint on the line below it.
        int description = Array.FindIndex(
            lines,
            line => line.Contains("A obter a lista de programas instalados...", StringComparison.Ordinal));
        Assert.True(description >= 0, "the initial progress description was never rendered");
        Assert.DoesNotContain(OperationCanceller.CancelHint, lines[description]);
        Assert.Equal(OperationCanceller.CancelHint, lines[description + 1].Trim());

        // Counted phase: the label states the count, the hint is still a separate line below.
        int counted = Array.FindIndex(
            lines,
            line => line.Contains("A verificar actualizações... (1/2)", StringComparison.Ordinal));
        Assert.True(counted >= 0, "the counted lookup label was never rendered");
        Assert.DoesNotContain(OperationCanceller.CancelHint, lines[counted]);
        Assert.Contains(lines.Skip(counted + 1), line => line.Trim() == OperationCanceller.CancelHint);

        // The hint is never appended inline to a label.
        Assert.DoesNotContain($" · {OperationCanceller.CancelHint}", output);
    }
}
