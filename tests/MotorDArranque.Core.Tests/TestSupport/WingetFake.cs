using MotorDArranque.Core.Processes;

namespace MotorDArranque.Core.Tests.TestSupport;

internal static class WingetFake
{
    public static bool IsVerb(ProcessRunRequest request, string verb)
        => request.Arguments.Count > 0
           && string.Equals(request.Arguments[0], verb, StringComparison.Ordinal);

    public static string? GetArgumentValue(ProcessRunRequest request, string name)
    {
        for (int i = 0; i < request.Arguments.Count - 1; i++)
        {
            if (string.Equals(request.Arguments[i], name, StringComparison.Ordinal))
            {
                return request.Arguments[i + 1];
            }
        }

        return null;
    }

    public static ProcessRunResult Exit(int exitCode, string stdout = "", string stderr = "") => new()
    {
        Started = true,
        ExitCode = exitCode,
        StandardOutput = stdout,
        StandardError = stderr,
    };
}
