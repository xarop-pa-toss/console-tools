using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the mapping between the operator's inventory filter and the Core lookup scope: the radio mode
/// decides how many packages a load asks winget about (the bug was that every load resolved all ~116 exported
/// packages even when the view only showed the ~9 proven ones).
/// </summary>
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

        Assert.Equal(
            "A verificar actualizações dos pacotes instalados por WinGet/Loja... (3/9) · q / Ctrl+C cancela",
            label);
    }

    [Fact]
    public void ProgressLabel_KeepsTheOriginalWordingWhenEveryPackageIsLookedUp()
    {
        string label = InventoryLoader.ProgressLabel(scopedLookup: false, completed: 3, total: 9);

        Assert.Equal("A verificar actualizações... (3/9) · q / Ctrl+C cancela", label);
    }

    [Fact]
    public void InitialProgressLabel_CarriesTheCancelHint()
    {
        Assert.Equal(
            "A obter a lista de programas instalados... · q / Ctrl+C cancela",
            InventoryLoader.InitialProgressLabel);
    }
}
