using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;

namespace MotorDArranque.Core.Tools;

/// <summary>
/// General tool surface implemented by every tool, software or not.
/// A non-software tool (for example TeleDroid device control) implements only this interface and exposes its
/// own operations through <see cref="ExecuteAsync"/>; it is never forced into the software model.
/// A software tool additionally implements <see cref="ISoftwareTool"/>.
/// </summary>
public interface ITool
{
    /// <summary>Identity and capabilities advertised to the controller.</summary>
    ToolDescriptor Descriptor { get; }

    /// <summary>
    /// Executes a named operation on this tool. Expected failures are returned as a failed
    /// <see cref="OperationResult{T}"/>; cancellation throws <see cref="OperationCanceledException"/>.
    /// </summary>
    Task<OperationResult<ToolOperationResult>> ExecuteAsync(
        OperationRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
