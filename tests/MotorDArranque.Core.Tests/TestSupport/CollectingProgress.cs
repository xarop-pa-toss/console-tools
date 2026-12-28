namespace MotorDArranque.Core.Tests.TestSupport;

internal sealed class CollectingProgress<T> : IProgress<T>
{
    private readonly object _gate = new();
    private readonly List<T> _values = [];

    public IReadOnlyList<T> Values
    {
        get
        {
            lock (_gate)
            {
                return _values.ToList();
            }
        }
    }

    public void Report(T value)
    {
        lock (_gate)
        {
            _values.Add(value);
        }
    }
}
