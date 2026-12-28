using System.Text;

namespace MotorDArranque.Core.Tests.TestSupport;

/// <summary>
/// Temporary Windows batch script used to drive real short-lived processes in process runner tests.
/// </summary>
internal sealed class TempScript : IDisposable
{
    public TempScript(string content)
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"mda-core-test-{Guid.NewGuid():N}.cmd");
        string normalized = content.Replace("\r\n", "\n").Replace("\n", "\r\n");
        File.WriteAllText(Path, normalized, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string CommandInterpreter => Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            File.Delete(Path);
        }
        catch (IOException)
        {
        }
    }
}
