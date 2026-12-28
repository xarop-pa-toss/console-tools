namespace MotorDArranque.Tui.Utils;

/// <summary>
/// Minimal <see cref="IProgress{T}"/> that invokes a delegate inline on the reporting thread.
/// </summary>
/// <remarks>
/// Core serialises its progress reports (<c>WingetSoftwareTool.Report</c> holds a gate around
/// <c>IProgress{T}.Report</c>), and <see cref="Progress{T}"/> would bounce each report onto the thread
/// pool, so reporting inline keeps the stream ordered and lets the Spectre task be updated in place.
/// </remarks>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
    private readonly Action<T> _report = report ?? throw new ArgumentNullException(nameof(report));

    /// <inheritdoc />
    public void Report(T value) => _report(value);
}
