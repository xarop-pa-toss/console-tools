using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Transport;

/// <summary>
/// Controller-side handle to one agent, independent of the transport technology (D3 is open: the concrete
/// transport lives outside Core and is chosen in Phase 3). Contract only; Core ships no implementation.
/// </summary>
/// <remarks>
/// Expected failures return a failed result rather than throwing: <see cref="OperationErrorCode.Unreachable"/>
/// when the agent cannot be reached (this doubles as the reachability signal), <see cref="OperationErrorCode.PermissionDenied"/>
/// when the caller is not authorized, <see cref="OperationErrorCode.NotFound"/> for unknown job ids and
/// <see cref="OperationErrorCode.Timeout"/> when the agent does not answer in time. Cancellation throws
/// <see cref="OperationCanceledException"/>.
/// </remarks>
public interface IAgentLink
{
    /// <summary>Fetches agent identity and the tools/capabilities it advertises. Also serves as the reachability probe.</summary>
    Task<OperationResult<AgentInfo>> GetAgentInfoAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches the current software state reported by the agent's software tool.
    /// <paramref name="toolId"/> selects a specific tool; <c>null</c> uses the agent's default software tool.
    /// </summary>
    Task<OperationResult<SoftwareState>> GetSoftwareStateAsync(
        string? toolId = null,
        CancellationToken cancellationToken = default);

    /// <summary>Submits an operation for execution and returns the accepted job (with its assigned id and queued status).</summary>
    Task<OperationResult<Job>> SubmitJobAsync(
        OperationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches the current state and, once terminal, the result of a previously submitted job.</summary>
    Task<OperationResult<Job>> GetJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);

    /// <summary>Requests cancellation of a queued or running job.</summary>
    Task<OperationResult> CancelJobAsync(
        string jobId,
        CancellationToken cancellationToken = default);
}
