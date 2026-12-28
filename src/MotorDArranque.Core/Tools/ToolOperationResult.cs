namespace MotorDArranque.Core.Tools;

/// <summary>
/// Structured payload returned by the general tool operation surface (<see cref="ITool.ExecuteAsync"/>).
/// </summary>
public sealed record ToolOperationResult
{
    /// <summary>Identifier of the tool that executed the operation.</summary>
    public string ToolId { get; init; } = string.Empty;

    /// <summary>Operation name that was executed.</summary>
    public string Operation { get; init; } = string.Empty;

    /// <summary>Optional short summary message.</summary>
    public string? Message { get; init; }

    /// <summary>Flat string outputs of the operation (for example <c>packageId</c>, <c>exitCode</c>).</summary>
    public IReadOnlyDictionary<string, string> Output { get; init; } = new Dictionary<string, string>();
}
