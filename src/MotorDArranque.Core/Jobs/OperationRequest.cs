namespace MotorDArranque.Core.Jobs;

/// <summary>
/// Tool-agnostic request to execute one named operation on one tool.
/// This is the payload a controller dispatches and a job carries; software tools also expose typed methods
/// through <c>ISoftwareTool</c>.
/// </summary>
public sealed record OperationRequest
{
    /// <summary>Identifier of the tool that must execute the operation (matches <c>ToolDescriptor.Id</c>).</summary>
    public string ToolId { get; init; } = string.Empty;

    /// <summary>Operation name. Software tools use the constants in <c>SoftwareOperations</c>.</summary>
    public string Operation { get; init; } = string.Empty;

    /// <summary>Flat string arguments for the operation (for example <c>id</c>, <c>version</c>, <c>source</c>).</summary>
    public IReadOnlyDictionary<string, string> Arguments { get; init; } = new Dictionary<string, string>();
}
