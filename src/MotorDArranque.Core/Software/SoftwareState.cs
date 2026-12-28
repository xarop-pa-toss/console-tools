namespace MotorDArranque.Core.Software;

/// <summary>
/// Point-in-time snapshot of the software state reported by one software tool on one machine.
/// </summary>
public sealed record SoftwareState
{
    /// <summary>Identifier of the tool that produced the snapshot (matches <c>ToolDescriptor.Id</c>).</summary>
    public string ToolId { get; init; } = string.Empty;

    /// <summary>Packages in the snapshot.</summary>
    public IReadOnlyList<SoftwareItem> Items { get; init; } = Array.Empty<SoftwareItem>();

    /// <summary>UTC instant at which the snapshot was captured.</summary>
    public DateTimeOffset CapturedAt { get; init; }
}
