using System.Runtime.InteropServices;

namespace MotorDArranque.Tui.Cancellation;

/// <summary>
/// Production <see cref="IConsoleInputInjector"/>: writes an Esc key press into the Windows console input
/// buffer through <c>GetStdHandle(STD_INPUT_HANDLE)</c> + <c>WriteConsoleInputW</c>.
/// </summary>
/// <remarks>
/// <para>
/// Spectre's list prompts (<c>SelectionPrompt</c> / <c>MultiSelectionPrompt</c>) wire Esc to their
/// <c>CancelResult</c>, so synthesising Esc while the operator sits in such a prompt gives Ctrl+C the same
/// cancel/back path as pressing Esc — in the real Windows console and in Windows Terminal, which share the
/// console input buffer the prompt is reading from. The prompt consumes the injected key and runs its own
/// cleanup (render hook, cursor restore), which a cancellation-token abort would skip.
/// </para>
/// <para>
/// Prompts that ignore Esc (<c>TextPrompt</c> / <c>ConfirmationPrompt</c>) are cancelled through their token
/// instead — see <see cref="PromptCancelMode.Cancellation"/>. When stdin is redirected or the host has no
/// console (tests, services, pipes) there is no prompt to cancel and the injector is a no-op.
/// </para>
/// </remarks>
public sealed class WindowsConsoleInputInjector : IConsoleInputInjector
{
    private const int StdInputHandle = -10;
    private const ushort KeyEventType = 0x0001;
    private const ushort EscapeVirtualKey = 0x1B;
    private const ushort EscapeScanCode = 0x01;
    private const ushort EscapeCharacter = 0x1B;

    /// <inheritdoc />
    public bool TryInjectCancel()
    {
        if (!CanInject(OperatingSystem.IsWindows(), Console.IsInputRedirected))
        {
            return false;
        }

        try
        {
            IntPtr handle = GetStdHandle(StdInputHandle);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return false;
            }

            // Key down then key up, the same pair the console itself produces for an Esc press.
            return WriteKey(handle, keyDown: true) && WriteKey(handle, keyDown: false);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException)
        {
            // No usable console API on this host: there is no prompt to cancel.
            return false;
        }
    }

    /// <summary>
    /// Pure guard: injection is only meaningful on Windows with an interactive (non-redirected) stdin.
    /// </summary>
    internal static bool CanInject(bool isWindows, bool isInputRedirected) => isWindows && !isInputRedirected;

    private static bool WriteKey(IntPtr handle, bool keyDown)
    {
        var record = new InputRecord
        {
            EventType = KeyEventType,
            KeyDown = keyDown ? 1 : 0,
            RepeatCount = 1,
            VirtualKeyCode = EscapeVirtualKey,
            VirtualScanCode = EscapeScanCode,
            UnicodeChar = EscapeCharacter,
            ControlKeyState = 0,
        };

        return WriteConsoleInput(handle, ref record, 1, out _) != 0;
    }

    /// <summary>
    /// The <c>KEY_EVENT_RECORD</c> arm of the Win32 <c>INPUT_RECORD</c> union, flattened to its exact 20-byte
    /// layout (<c>EventType</c> at 0, the key event at offset 4).
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    internal struct InputRecord
    {
        [FieldOffset(0)]
        public ushort EventType;

        [FieldOffset(4)]
        public int KeyDown;

        [FieldOffset(8)]
        public ushort RepeatCount;

        [FieldOffset(10)]
        public ushort VirtualKeyCode;

        [FieldOffset(12)]
        public ushort VirtualScanCode;

        [FieldOffset(14)]
        public ushort UnicodeChar;

        [FieldOffset(16)]
        public uint ControlKeyState;
    }

    // DllImport (not LibraryImport) keeps the project free of unsafe code: ALLOWUNSAFE is not enabled and
    // these two blittable signatures need no marshalling beyond the pointer-sized handle.
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", EntryPoint = "WriteConsoleInputW", SetLastError = true)]
    private static extern int WriteConsoleInput(
        IntPtr hConsoleInput,
        ref InputRecord lpBuffer,
        uint nLength,
        out uint lpNumberOfEventsWritten);
}
