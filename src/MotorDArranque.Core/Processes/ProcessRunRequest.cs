namespace MotorDArranque.Core.Processes;

/// <summary>
/// Description of a child process to run. Arguments are passed as a list (never concatenated into a command
/// line string), so quoting is handled per argument by the platform.
/// </summary>
public sealed record ProcessRunRequest
{
    /// <summary>Executable name or path.</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>Arguments, one element per argument; passed through <c>ProcessStartInfo.ArgumentList</c>.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    /// <summary>Optional working directory; <c>null</c> keeps the current directory.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Optional timeout. When it elapses the process tree is killed and the run is reported as timed out.</summary>
    public TimeSpan? Timeout { get; init; }
}
