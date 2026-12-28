using System.Text.RegularExpressions;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Pure parser for <c>winget show --id &lt;id&gt; --exact</c> text output.
/// </summary>
/// <remarks>
/// Winget emits progress spinner frames separated by carriage returns and may emit ANSI escape sequences, so
/// the parser strips ANSI codes and splits on both CR and LF before inspecting lines. It never throws; any
/// missing field degrades to <c>null</c> / <see cref="SoftwareVersion.Unknown"/>.
/// </remarks>
public static partial class WingetShowParser
{
    private static readonly string[] VersionLabels = ["Version", "Versão", "Versao", "Versión", "Versione"];

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscapeRegex();

    /// <summary>
    /// Extracts the package name and available version from winget show output.
    /// </summary>
    /// <param name="stdout">Standard output of <c>winget show</c>.</param>
    /// <param name="expectedId">
    /// When provided, the package header is located by the bracketed identifier (for example <c>[Git.Git]</c>)
    /// instead of the English literal <c>Found</c>, which makes header detection resilient to localized output.
    /// The leading status word before the package name (winget's localized "Found") is dropped, and the
    /// <c>Version</c> label is only read after the matched header.
    /// </param>
    public static WingetShowInfo Parse(string? stdout, string? expectedId = null)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return new WingetShowInfo();
        }

        string cleaned = AnsiEscapeRegex().Replace(stdout, string.Empty);
        string[] lines = cleaned.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        string? name = null;
        int headerIndex = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            if (TryParseHeader(lines[i], expectedId, out string? parsedName))
            {
                headerIndex = i;
                name = parsedName;
                break;
            }
        }

        SoftwareVersion? version = null;
        int versionStart = headerIndex >= 0 ? headerIndex + 1 : 0;
        for (int i = versionStart; i < lines.Length; i++)
        {
            if (TryParseVersionLine(lines[i], out SoftwareVersion parsedVersion))
            {
                version = parsedVersion;
                break;
            }
        }

        return new WingetShowInfo
        {
            Name = name,
            Version = version ?? SoftwareVersion.Unknown,
        };
    }

    private static bool TryParseHeader(string line, string? expectedId, out string? name)
    {
        name = null;

        if (!string.IsNullOrEmpty(expectedId))
        {
            string bracketedId = $"[{expectedId}]";
            int bracketIndex = line.IndexOf(bracketedId, StringComparison.OrdinalIgnoreCase);
            if (bracketIndex <= 0)
            {
                return false;
            }

            // The header is "<localized Found> <name> [<id>]": drop the status word and keep the name.
            string[] tokens = line[..bracketIndex].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > 1)
            {
                name = string.Join(' ', tokens.Skip(1));
            }

            return true;
        }

        int foundIndex = line.IndexOf("Found", StringComparison.OrdinalIgnoreCase);
        if (foundIndex < 0)
        {
            return false;
        }

        int openBracket = line.IndexOf('[', foundIndex + "Found".Length);
        if (openBracket < 0)
        {
            return false;
        }

        string trimmed = line[(foundIndex + "Found".Length)..openBracket].Trim();
        name = trimmed.Length == 0 ? null : trimmed;
        return true;
    }

    private static bool TryParseVersionLine(string line, out SoftwareVersion version)
    {
        version = SoftwareVersion.Unknown;
        int colonIndex = line.IndexOf(':');
        if (colonIndex <= 0)
        {
            return false;
        }

        string label = line[..colonIndex].Trim();
        if (!VersionLabels.Any(candidate => label.Equals(candidate, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        string value = line[(colonIndex + 1)..].Trim();
        if (value.Length == 0)
        {
            return false;
        }

        version = SoftwareVersion.Parse(value);
        return true;
    }
}
