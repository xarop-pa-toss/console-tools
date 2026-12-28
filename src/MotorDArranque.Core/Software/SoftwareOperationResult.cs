namespace MotorDArranque.Core.Software;

/// <summary>
/// Structured outcome of a successful package-level software operation.
/// </summary>
public sealed record SoftwareOperationResult
{
    /// <summary>Package identifier the operation targeted.</summary>
    public string PackageId { get; init; } = string.Empty;

    /// <summary>Which operation was performed.</summary>
    public SoftwareOperationKind Operation { get; init; }

    /// <summary>
    /// Raw exit code reported by the underlying provider, when the provider is process-backed.
    /// Zero on success; <c>null</c> when the provider has no exit code concept.
    /// </summary>
    public int? ExitCode { get; init; }

    /// <summary>Optional provider-neutral summary message; <c>null</c> when there is nothing to add.</summary>
    public string? Message { get; init; }
}
