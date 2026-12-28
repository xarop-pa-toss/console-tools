using System.Text.Json.Serialization;

namespace MotorDArranque.Core.Results;

/// <summary>
/// Stable, transport-friendly classification of domain operation failures.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OperationErrorCode>))]
public enum OperationErrorCode
{
    /// <summary>Unclassified failure.</summary>
    Unknown = 0,

    /// <summary>The request itself is malformed (empty identifier, invalid combination of arguments).</summary>
    InvalidRequest,

    /// <summary>The requested package or resource does not exist.</summary>
    NotFound,

    /// <summary>More than one resource matched the request.</summary>
    AmbiguousMatch,

    /// <summary>The package is already present in the requested state.</summary>
    AlreadyInstalled,

    /// <summary>The package is not installed, so the requested operation cannot apply.</summary>
    NotInstalled,

    /// <summary>The tool does not support the requested operation.</summary>
    NotSupported,

    /// <summary>The tool could not be started or is not installed on the machine.</summary>
    ToolUnavailable,

    /// <summary>The operation was denied for lack of privileges or policy.</summary>
    PermissionDenied,

    /// <summary>The tool ran and reported a failure.</summary>
    ToolFailure,

    /// <summary>Output produced by the tool could not be parsed.</summary>
    ParseError,

    /// <summary>A local file operation (temporary export file, manifest file) failed.</summary>
    IoError,

    /// <summary>The operation did not complete in the allotted time.</summary>
    Timeout,

    /// <summary>The operation was cancelled by the tool or a remote signal.</summary>
    Cancelled,

    /// <summary>The remote agent could not be reached.</summary>
    Unreachable,
}
