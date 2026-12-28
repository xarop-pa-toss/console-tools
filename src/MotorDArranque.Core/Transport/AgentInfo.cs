using MotorDArranque.Core.Tools;

namespace MotorDArranque.Core.Transport;

/// <summary>
/// Identity and advertised tools of an agent, returned by <see cref="IAgentLink.GetAgentInfoAsync"/>.
/// </summary>
public sealed record AgentInfo
{
    /// <summary>Stable identifier of the agent instance.</summary>
    public string AgentId { get; init; } = string.Empty;

    /// <summary>Machine name the agent runs on.</summary>
    public string MachineName { get; init; } = string.Empty;

    /// <summary>Agent runtime version.</summary>
    public string AgentVersion { get; init; } = string.Empty;

    /// <summary>Tools installed and enabled on the agent, with their capabilities.</summary>
    public IReadOnlyList<ToolDescriptor> Tools { get; init; } = Array.Empty<ToolDescriptor>();
}
