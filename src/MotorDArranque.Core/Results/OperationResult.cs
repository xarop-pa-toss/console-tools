namespace MotorDArranque.Core.Results;

/// <summary>
/// Result of a domain operation that produces no payload.
/// </summary>
/// <remarks>
/// Error policy (applies to all domain operations in Core):
/// <list type="bullet">
/// <item><description>Expected failures — invalid input, package not found, tool non-zero exit, timeout,
/// unavailable tool, parse or I/O failure — are returned as a failed result carrying an
/// <see cref="OperationError"/>. They never throw.</description></item>
/// <item><description>Exceptions are reserved for programming errors (for example a null argument that the
/// caller contract forbids) and, following the .NET convention, for cooperative cancellation: an operation
/// whose <see cref="CancellationToken"/> is cancelled throws <see cref="OperationCanceledException"/>.
/// The job layer translates that exception into <c>JobStatus.Cancelled</c>.</description></item>
/// </list>
/// </remarks>
public sealed record OperationResult
{
    /// <summary>True when the operation completed successfully.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Failure details; non-null when <see cref="IsSuccess"/> is false.</summary>
    public OperationError? Error { get; init; }

    /// <summary>Creates a successful result.</summary>
    public static OperationResult Success() => new() { IsSuccess = true };

    /// <summary>Creates a failed result from an error.</summary>
    public static OperationResult Failure(OperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult { Error = error };
    }

    /// <summary>Creates a failed result from a code, message and optional detail.</summary>
    public static OperationResult Failure(OperationErrorCode code, string message, string? detail = null)
        => Failure(new OperationError { Code = code, Message = message, Detail = detail });
}

/// <summary>
/// Result of a domain operation that produces a payload of type <typeparamref name="T"/>.
/// Follows the same error and cancellation policy as <see cref="OperationResult"/>.
/// </summary>
public sealed record OperationResult<T>
{
    /// <summary>True when the operation completed successfully.</summary>
    public bool IsSuccess { get; init; }

    /// <summary>Payload; meaningful only when <see cref="IsSuccess"/> is true.</summary>
    public T? Value { get; init; }

    /// <summary>Failure details; non-null when <see cref="IsSuccess"/> is false.</summary>
    public OperationError? Error { get; init; }

    /// <summary>Creates a successful result carrying <paramref name="value"/>.</summary>
    public static OperationResult<T> Success(T value) => new() { IsSuccess = true, Value = value };

    /// <summary>Creates a failed result from an error.</summary>
    public static OperationResult<T> Failure(OperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult<T> { Error = error };
    }

    /// <summary>Creates a failed result from a code, message and optional detail.</summary>
    public static OperationResult<T> Failure(OperationErrorCode code, string message, string? detail = null)
        => Failure(new OperationError { Code = code, Message = message, Detail = detail });
}
