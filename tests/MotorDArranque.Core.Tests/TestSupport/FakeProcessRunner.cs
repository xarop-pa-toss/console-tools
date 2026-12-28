using MotorDArranque.Core.Processes;

namespace MotorDArranque.Core.Tests.TestSupport;

internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> _handler;
    private readonly object _gate = new();
    private readonly List<ProcessRunRequest> _requests = [];

    public FakeProcessRunner(Func<ProcessRunRequest, CancellationToken, Task<ProcessRunResult>> handler)
    {
        _handler = handler;
    }

    public static FakeProcessRunner FromResult(Func<ProcessRunRequest, ProcessRunResult> handler)
        => new((request, _) => Task.FromResult(handler(request)));

    public IReadOnlyList<ProcessRunRequest> Requests
    {
        get
        {
            lock (_gate)
            {
                return _requests.ToList();
            }
        }
    }

    public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            _requests.Add(request);
        }

        return _handler(request, cancellationToken);
    }
}
