namespace MotorDArranque.Core.Tools;

/// <summary>
/// Identity and capability descriptor of a tool, advertised by an agent so the controller can adapt to the
/// tools a client actually has installed.
/// </summary>
public sealed record ToolDescriptor
{
    /// <summary>Stable unique tool identifier (for example <c>winget</c>), used as <c>OperationRequest.ToolId</c>.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable tool name.</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>Version of the tool adapter or provider, when known.</summary>
    public string Version { get; init; } = string.Empty;

    /// <summary>Short description of what the tool does.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Capability identifiers; see <see cref="ToolCapabilities"/>.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();
}
