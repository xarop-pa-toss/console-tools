using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Information extracted from <c>winget show --id &lt;id&gt;</c> output.
/// </summary>
public sealed record WingetShowInfo
{
    /// <summary>Display name from the package header, or <c>null</c> when the header was not found.</summary>
    public string? Name { get; init; }

    /// <summary>Available version from the <c>Version</c> label; <see cref="SoftwareVersion.Unknown"/> when absent.</summary>
    public SoftwareVersion Version { get; init; } = SoftwareVersion.Unknown;
}
