using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Tools;

/// <summary>
/// Software-catalog lookup capability: search a tool's package catalog without changing machine state.
/// </summary>
/// <remarks>
/// Kept separate from <see cref="ISoftwareTool"/> on purpose: the inventory/install contract does not grow,
/// and a tool that only manages already-installed software is not forced to implement catalog search. A tool
/// that supports both (for example the winget adapter) implements both interfaces and advertises the same
/// <see cref="ITool.Descriptor"/>. All methods follow the Core error policy: expected failures are returned
/// as failed results, cancellation throws <see cref="OperationCanceledException"/>, progress is reported
/// exclusively via <see cref="IProgress{T}"/>.
/// </remarks>
public interface ISoftwareCatalog : ITool
{
    /// <summary>
    /// Searches the catalog for packages matching <paramref name="query"/>. A query that matches nothing is a
    /// successful result carrying an empty list, not a failure.
    /// </summary>
    /// <param name="query">Search text (name, id, moniker or tag); a blank query is an invalid request.</param>
    /// <param name="source">Optional source name to restrict the search to (for example <c>winget</c>).</param>
    Task<OperationResult<IReadOnlyList<SoftwareSearchResult>>> SearchAsync(
        string query,
        string? source = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
