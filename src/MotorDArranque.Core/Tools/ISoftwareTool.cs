using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Tools;

/// <summary>
/// Software-state capability: inventory of installed packages and install/uninstall/upgrade/export/import
/// operations. Software tools (for example the winget adapter) implement this interface in addition to
/// <see cref="ITool"/>. Tools that manage software through a non-software action surface are not required to
/// implement it, and controller logic for desired-state manifests depends only on this capability.
/// </summary>
/// <remarks>
/// All methods follow the Core error policy: expected failures are returned as failed results, cancellation
/// throws <see cref="OperationCanceledException"/>, progress is reported exclusively via <see cref="IProgress{T}"/>.
/// </remarks>
public interface ISoftwareTool : ITool
{
    /// <summary>
    /// Captures the installed software state, merging catalog lookups (name, available version) when
    /// <see cref="SoftwareInventoryOptions.ResolveAvailableVersions"/> is enabled.
    /// </summary>
    Task<OperationResult<SoftwareState>> GetInventoryAsync(
        SoftwareInventoryOptions? options = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Installs a package.</summary>
    Task<OperationResult<SoftwareOperationResult>> InstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Uninstalls a package.</summary>
    Task<OperationResult<SoftwareOperationResult>> UninstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Upgrades a package to the latest or requested version.</summary>
    Task<OperationResult<SoftwareOperationResult>> UpgradeAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>Exports the installed packages as a tool-neutral desired-state manifest.</summary>
    Task<OperationResult<PackageManifest>> ExportManifestAsync(
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a manifest, installing every package it requires. An empty manifest is a successful no-op.
    /// </summary>
    Task<OperationResult> ImportManifestAsync(
        PackageManifest manifest,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
