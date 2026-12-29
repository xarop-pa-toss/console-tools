using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;

namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Stub software tool and catalog driven by per-test delegates: each handler is configured only by the
/// tests that need it, and any unconfigured call fails loudly instead of passing silently.
/// </summary>
internal sealed class FakeSoftwareTool : ISoftwareTool, ISoftwareCatalog
{
    public Func<string, string?, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<IReadOnlyList<SoftwareSearchResult>>>>? SearchHandler { get; init; }

    public Func<SoftwarePackageRequest, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<SoftwareOperationResult>>>? InstallHandler { get; init; }

    public Func<SoftwarePackageRequest, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<SoftwareOperationResult>>>? UninstallHandler { get; init; }

    public Func<SoftwarePackageRequest, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<SoftwareOperationResult>>>? UpgradeHandler { get; init; }

    public Func<SoftwareInventoryOptions?, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<SoftwareState>>>? InventoryHandler { get; init; }

    public Func<PackageManifest, IProgress<ToolProgress>?, CancellationToken, Task<OperationResult>>? ImportHandler { get; init; }

    public Func<IProgress<ToolProgress>?, CancellationToken, Task<OperationResult<PackageManifest>>>? ExportHandler { get; init; }

    public ToolDescriptor Descriptor { get; } = new() { Id = "fake", DisplayName = "Fake" };

    public Task<OperationResult<IReadOnlyList<SoftwareSearchResult>>> SearchAsync(
        string query,
        string? source = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(SearchHandler, "search")(query, source, progress, cancellationToken);

    public Task<OperationResult<SoftwareOperationResult>> InstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(InstallHandler, "install")(request, progress, cancellationToken);

    public Task<OperationResult<SoftwareOperationResult>> UninstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(UninstallHandler, "uninstall")(request, progress, cancellationToken);

    public Task<OperationResult<SoftwareOperationResult>> UpgradeAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(UpgradeHandler, "upgrade")(request, progress, cancellationToken);

    public Task<OperationResult<SoftwareState>> GetInventoryAsync(
        SoftwareInventoryOptions? options = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(InventoryHandler, "inventory")(options, progress, cancellationToken);

    public Task<OperationResult<PackageManifest>> ExportManifestAsync(
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(ExportHandler, "export")(progress, cancellationToken);

    public Task<OperationResult> ImportManifestAsync(
        PackageManifest manifest,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => Require(ImportHandler, "import")(manifest, progress, cancellationToken);

    public Task<OperationResult<ToolOperationResult>> ExecuteAsync(
        OperationRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The fake tool does not execute named operations.");

    private static T Require<T>(T? handler, string operation)
        where T : class
        => handler ?? throw new NotSupportedException($"The fake tool has no '{operation}' handler configured.");
}
