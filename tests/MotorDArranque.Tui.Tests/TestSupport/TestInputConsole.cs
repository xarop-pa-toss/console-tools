using Spectre.Console;
using Spectre.Console.Rendering;

namespace MotorDArranque.Tui.Tests.TestSupport;

/// <summary>
/// Console decorator that keeps every <see cref="TestConsole"/> behaviour but swaps the input for a
/// <see cref="CancellableTestInput"/>, so a test can cancel a prompt while it is genuinely waiting for a key.
/// </summary>
internal sealed class TestInputConsole(IAnsiConsole inner, IAnsiConsoleInput input) : IAnsiConsole
{
    public Profile Profile => inner.Profile;

    public IAnsiConsoleCursor Cursor => inner.Cursor;

    public IAnsiConsoleInput Input => input;

    public IExclusivityMode ExclusivityMode => inner.ExclusivityMode;

    public RenderPipeline Pipeline => inner.Pipeline;

    public void Clear(bool home) => inner.Clear(home);

    public void Write(IRenderable renderable) => inner.Write(renderable);

    public void WriteAnsi(Action<AnsiWriter> action) => inner.WriteAnsi(action);
}

/// <summary>
/// Input double that behaves like Spectre's production <c>DefaultInput</c>: <see cref="ReadKeyAsync"/> polls
/// for a pending key and honours the cancellation token instead of ignoring it (the stock
/// <see cref="Spectre.Console.Testing.TestConsoleInput"/> completes immediately). This lets tests exercise
/// a prompt cancelled while it is waiting on the console.
/// </summary>
internal sealed class CancellableTestInput : IAnsiConsoleInput
{
    private readonly Queue<ConsoleKeyInfo> _keys = [];
    private readonly object _gate = new();
    private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once a read is actually waiting for a key (no key queued).</summary>
    public Task Waiting => _waiting.Task;

    /// <summary>Queues one key press, like <c>TestConsoleInput.PushKey</c>.</summary>
    public void PushKey(ConsoleKey key)
    {
        lock (_gate)
        {
            _keys.Enqueue(new ConsoleKeyInfo((char)key, key, false, false, false));
        }
    }

    /// <summary>Queues the characters of <paramref name="text"/>.</summary>
    public void PushText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        lock (_gate)
        {
            foreach (char character in text)
            {
                _keys.Enqueue(new ConsoleKeyInfo(character, (ConsoleKey)character, false, false, char.IsUpper(character)));
            }
        }
    }

    /// <inheritdoc />
    public bool IsKeyAvailable()
    {
        lock (_gate)
        {
            return _keys.Count > 0;
        }
    }

    /// <inheritdoc />
    public ConsoleKeyInfo? ReadKey(bool intercept)
    {
        lock (_gate)
        {
            if (_keys.Count == 0)
            {
                throw new InvalidOperationException("No input available.");
            }

            return _keys.Dequeue();
        }
    }

    /// <inheritdoc />
    public async Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken)
    {
        while (true)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            lock (_gate)
            {
                if (_keys.Count > 0)
                {
                    return _keys.Dequeue();
                }
            }

            _waiting.TrySetResult();
            await Task.Delay(5, cancellationToken).ConfigureAwait(false);
        }
    }
}
