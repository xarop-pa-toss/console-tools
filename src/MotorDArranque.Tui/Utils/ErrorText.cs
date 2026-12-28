using MotorDArranque.Core.Results;

namespace MotorDArranque.Tui.Utils;

/// <summary>Turns a Core <see cref="OperationError"/> into one plain-text line for the UI.</summary>
internal static class ErrorText
{
    /// <summary>
    /// Returns the Core message plus its technical detail when present, or <paramref name="fallback"/>
    /// when Core gave no message. The text is plain: panels escape it before rendering.
    /// </summary>
    public static string Describe(OperationError? error, string fallback)
    {
        if (error is null || string.IsNullOrWhiteSpace(error.Message))
        {
            return fallback;
        }

        return string.IsNullOrWhiteSpace(error.Detail)
            ? error.Message
            : $"{error.Message} ({error.Detail})";
    }
}
