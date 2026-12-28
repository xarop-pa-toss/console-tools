using System.Text.RegularExpressions;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Pure parser for the table text printed by <c>winget search &lt;query&gt;</c>.
/// </summary>
/// <remarks>
/// <para>
/// Winget prints a fixed-width table: a header line, a dashed separator line, then one row per match. It also
/// emits progress spinner frames separated by carriage returns and may emit ANSI escape sequences, so the
/// input is stripped of ANSI codes and split on both CR and LF before lines are inspected.
/// </para>
/// <para>
/// Columns are mapped by their localized header label (English, Portuguese, Spanish, French, German, Italian,
/// Dutch, Polish, Russian and CJK labels are recognized). Rows are sliced at the header column offsets, which
/// keeps names containing spaces (for example <c>GitHub CLI</c>) and the optional <c>Match</c> column
/// (<c>Tag: github</c>) intact; columns that are not recognized (such as <c>Match</c>) are ignored. When the
/// header cannot be recognized at all, rows fall back to whitespace-gap splitting so results are still
/// produced. Parsing never throws: anything that is not a package row (footer lines such as
/// <c>"2 packages found."</c>, spinner fragments, the "no package found" message) is skipped, so an empty
/// list means "nothing parsed".
/// </para>
/// </remarks>
public static partial class WingetSearchParser
{
    private const int MinSeparatorLength = 3;

    private static readonly HashSet<string> NameLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "name", "nome", "nombre", "nom", "naam", "nazwa", "имя", "名称", "名稱", "名前", "이름",
    };

    private static readonly HashSet<string> IdLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "identifier", "identificador", "identifiant", "identifikator",
    };

    private static readonly HashSet<string> VersionLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "version", "versão", "versao", "versión", "versione", "versie", "wersja", "версия", "版本", "バージョン", "버전",
    };

    private static readonly HashSet<string> SourceLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        "source", "origem", "origen", "origine", "quelle", "bron", "źródło", "источник", "源", "ソース", "원본",
    };

    [GeneratedRegex(@"\x1B\[[0-?]*[ -/]*[@-~]")]
    private static partial Regex AnsiEscapeRegex();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex ColumnGapRegex();

    /// <summary>
    /// Extracts the catalog results from <c>winget search</c> output. Returns an empty list when the output is
    /// empty, holds no table, or holds only a "no package found" message.
    /// </summary>
    public static IReadOnlyList<SoftwareSearchResult> Parse(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return Array.Empty<SoftwareSearchResult>();
        }

        string cleaned = AnsiEscapeRegex().Replace(stdout, string.Empty);
        string[] lines = cleaned
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();

        int separatorIndex = Array.FindIndex(lines, IsSeparatorLine);
        if (separatorIndex <= 0)
        {
            // No table at all: for example winget's "No package found matching input criteria." message.
            return Array.Empty<SoftwareSearchResult>();
        }

        HeaderToken[] header = ReadHeaderTokens(lines[separatorIndex - 1]);
        var columns = new ColumnMap(header);
        var results = new List<SoftwareSearchResult>();

        for (int i = separatorIndex + 1; i < lines.Length; i++)
        {
            // A query that spans several sources prints one table per source: a later header/separator pair
            // re-maps the columns instead of being parsed as rows.
            if (IsSeparatorLine(lines[i]))
            {
                columns = new ColumnMap(ReadHeaderTokens(lines[i - 1]));
                continue;
            }

            if (IsHeaderLine(lines[i]))
            {
                continue;
            }

            SoftwareSearchResult? row = columns.IsMapped
                ? columns.ParseRow(lines[i])
                : ParsePositionalRow(lines[i]);

            if (row is not null)
            {
                results.Add(row);
            }
        }

        return results;
    }

    private static bool IsSeparatorLine(string line)
        => line.Length >= MinSeparatorLength && line.All(c => c is '-' or '─');

    private static bool IsHeaderLine(string line)
        => ReadHeaderTokens(line).Any(token => IdLabels.Contains(token.Label));

    private static HeaderToken[] ReadHeaderTokens(string line)
    {
        var tokens = new List<HeaderToken>();
        int index = 0;
        while (index < line.Length)
        {
            if (char.IsWhiteSpace(line[index]))
            {
                index++;
                continue;
            }

            int start = index;
            while (index < line.Length && !char.IsWhiteSpace(line[index]))
            {
                index++;
            }

            tokens.Add(new HeaderToken(line[start..index], start));
        }

        return [.. tokens];
    }

    /// <summary>
    /// Fallback for an unrecognized header: split the row on runs of two or more spaces and take the first
    /// three cells as name, id and version. A trailing cell is taken as the source only when it cannot be a
    /// <c>Match</c> value (match values look like <c>Tag: github</c>).
    /// </summary>
    private static SoftwareSearchResult? ParsePositionalRow(string line)
    {
        string[] cells = ColumnGapRegex().Split(line);
        if (cells.Length < 2)
        {
            return null;
        }

        string id = cells[1].Trim();
        if (!IsPlausibleId(id))
        {
            return null;
        }

        string name = cells[0].Trim();
        string versionText = cells.Length >= 3 ? cells[2].Trim() : string.Empty;
        string source = string.Empty;
        if (cells.Length >= 4)
        {
            string last = cells[^1].Trim();
            if (last.Length > 0 && !last.Contains(':') && !last.Any(char.IsWhiteSpace))
            {
                source = last;
            }
        }

        return new SoftwareSearchResult
        {
            Id = id,
            Name = name,
            Version = SoftwareVersion.Parse(versionText),
            Source = source,
        };
    }

    /// <summary>A package id never contains whitespace; that is what keeps footer lines out of the results.</summary>
    private static bool IsPlausibleId(string id) => id.Length > 0 && !id.Any(char.IsWhiteSpace);

    private readonly record struct HeaderToken(string Label, int Start);

    private sealed class ColumnMap
    {
        private readonly HeaderToken[] _header;
        private readonly int _nameColumn = -1;
        private readonly int _idColumn = -1;
        private readonly int _versionColumn = -1;
        private readonly int _sourceColumn = -1;

        public ColumnMap(HeaderToken[] header)
        {
            _header = header;
            for (int i = 0; i < header.Length; i++)
            {
                string label = header[i].Label;
                if (_nameColumn < 0 && NameLabels.Contains(label))
                {
                    _nameColumn = i;
                }
                else if (_idColumn < 0 && IdLabels.Contains(label))
                {
                    _idColumn = i;
                }
                else if (_versionColumn < 0 && VersionLabels.Contains(label))
                {
                    _versionColumn = i;
                }
                else if (_sourceColumn < 0 && SourceLabels.Contains(label))
                {
                    _sourceColumn = i;
                }
            }
        }

        public bool IsMapped => _idColumn >= 0;

        public SoftwareSearchResult? ParseRow(string line)
        {
            string id = Slice(line, _idColumn);
            if (!IsPlausibleId(id))
            {
                return null;
            }

            return new SoftwareSearchResult
            {
                Id = id,
                Name = Slice(line, _nameColumn),
                Version = SoftwareVersion.Parse(Slice(line, _versionColumn)),
                Source = Slice(line, _sourceColumn),
            };
        }

        /// <summary>
        /// Reads the cell of <paramref name="column"/> by slicing between its header offset and the next
        /// column's offset. Columns past the end of the (trimmed) line and out-of-range names yield <c>""</c>.
        /// </summary>
        private string Slice(string line, int column)
        {
            if (column < 0 || column >= _header.Length)
            {
                return string.Empty;
            }

            int start = _header[column].Start;
            if (start >= line.Length)
            {
                return string.Empty;
            }

            int end = column + 1 < _header.Length
                ? Math.Min(_header[column + 1].Start, line.Length)
                : line.Length;

            return end <= start ? string.Empty : line[start..end].Trim();
        }
    }
}
