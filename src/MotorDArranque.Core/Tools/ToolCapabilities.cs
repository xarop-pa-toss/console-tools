namespace MotorDArranque.Core.Tools;

/// <summary>
/// Well-known capability identifiers advertised in <see cref="ToolDescriptor.Capabilities"/>.
/// Capability ids are an open set: a tool may advertise additional ids beyond these constants.
/// </summary>
public static class ToolCapabilities
{
    /// <summary>The tool manages software packages and implements <c>ISoftwareTool</c>.</summary>
    public const string Software = "software";

    /// <summary>The tool performs device actions (for example Android device control) rather than software management.</summary>
    public const string DeviceControl = "device.control";
}
