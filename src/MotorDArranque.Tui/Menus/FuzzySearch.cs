using System.Globalization;
using System.Text;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Presentation-side fuzzy search over the inventory rows: case- and diacritic-insensitive subsequence match
/// over each package's <see cref="SoftwareItem.Name"/> and <see cref="SoftwareItem.Id"/>, with a small
/// deterministic ranking.
/// </summary>
/// <remarks>
/// <para>
/// Everything here is pure (no console, no I/O, no Core call): it narrows an already loaded/filtered list and
/// is shared by the inventory table and the Actualizar / Desinstalar checklists. The query is trimmed; an
/// empty or whitespace query returns the input list unchanged in its original order, and a query that matches
/// nothing returns an empty list.
/// </para>
/// <para>
/// Scoring, per candidate text (the name and the id are scored separately and the best score wins):
/// <list type="bullet">
/// <item><description>the query must appear as an in-order subsequence of the folded text;</description></item>
/// <item><description>each matched character scores a base 10;</description></item>
/// <item><description>+12 when the matched character starts a word (position 0 or after a non-alphanumeric separator);</description></item>
/// <item><description>+15 when it continues a contiguous run from the previous matched character;</description></item>
/// <item><description>+20 when the match starts at the beginning of the text (prefix);</description></item>
/// <item><description>+100 when the folded text equals the folded query (exact match);</description></item>
/// <item><description>a small penalty (at most 10) for how late the first match starts.</description></item>
/// </list>
/// Ties break on the display name (the id when the name is blank), then on the id — both ordinal,
/// case-insensitive — so the order is deterministic regardless of the input order or the machine culture.
/// </para>
/// </remarks>
public static class FuzzySearch
{
    private const int BasePerCharacter = 10;
    private const int WordStartBonus = 12;
    private const int ContiguousBonus = 15;
    private const int PrefixBonus = 20;
    private const int ExactBonus = 100;
    private const int MaxStartPenalty = 10;

    /// <summary>
    /// Filters <paramref name="items"/> to the packages matching <paramref name="query"/> and returns them
    /// best score first (ties broken by name then id). An empty/whitespace query returns <paramref name="items"/>
    /// unchanged; a query that matches nothing returns an empty list.
    /// </summary>
    public static IReadOnlyList<SoftwareItem> Filter(IReadOnlyList<SoftwareItem> items, string? query)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (string.IsNullOrWhiteSpace(query))
        {
            return items;
        }

        string trimmed = query.Trim();
        return items
            .Select(item => (Item: item, Score: Score(item, trimmed)))
            .Where(candidate => candidate.Score is not null)
            .OrderByDescending(candidate => candidate.Score!.Value)
            .ThenBy(candidate => DisplayName(candidate.Item), StringComparer.OrdinalIgnoreCase)
            .ThenBy(candidate => candidate.Item.Id, StringComparer.OrdinalIgnoreCase)
            .Select(candidate => candidate.Item)
            .ToList();
    }

    /// <summary>
    /// True when <paramref name="item"/> matches <paramref name="query"/>; an empty/whitespace query matches
    /// everything (there is no search).
    /// </summary>
    public static bool Matches(SoftwareItem item, string? query)
    {
        ArgumentNullException.ThrowIfNull(item);

        return string.IsNullOrWhiteSpace(query) || Score(item, query) is not null;
    }

    /// <summary>
    /// Score of <paramref name="item"/> against <paramref name="query"/> (best of the name and id score), or
    /// <c>null</c> when the query is empty or does not match either field.
    /// </summary>
    public static int? Score(SoftwareItem item, string? query)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        int? nameScore = Score(item.Name, query);
        int? idScore = Score(item.Id, query);
        if (nameScore is null)
        {
            return idScore;
        }

        if (idScore is null)
        {
            return nameScore;
        }

        return Math.Max(nameScore.Value, idScore.Value);
    }

    /// <summary>
    /// Score of one display text against <paramref name="query"/>, or <c>null</c> when the query is empty or
    /// is not an in-order subsequence of the folded text. See the type remarks for the scoring rules.
    /// </summary>
    public static int? Score(string? text, string? query)
    {
        if (string.IsNullOrWhiteSpace(query) || string.IsNullOrEmpty(text))
        {
            return null;
        }

        string foldedQuery = Fold(query.Trim());
        string foldedText = Fold(text);
        if (foldedQuery.Length == 0 || foldedText.Length == 0)
        {
            return null;
        }

        int score = 0;
        int searchFrom = 0;
        int previousMatch = -1;
        int firstMatch = -1;

        foreach (char queryChar in foldedQuery)
        {
            int index = foldedText.IndexOf(queryChar, searchFrom);
            if (index < 0)
            {
                return null;
            }

            if (firstMatch < 0)
            {
                firstMatch = index;
            }

            score += BasePerCharacter;

            if (index == 0 || !char.IsLetterOrDigit(foldedText[index - 1]))
            {
                score += WordStartBonus;
            }

            if (previousMatch >= 0 && index == previousMatch + 1)
            {
                score += ContiguousBonus;
            }

            previousMatch = index;
            searchFrom = index + 1;
        }

        if (firstMatch == 0)
        {
            score += PrefixBonus;
        }

        if (string.Equals(foldedText, foldedQuery, StringComparison.Ordinal))
        {
            score += ExactBonus;
        }

        score -= Math.Min(firstMatch, MaxStartPenalty);
        return score;
    }

    /// <summary>Display name used for matching/ties: the name when present, otherwise the id.</summary>
    private static string DisplayName(SoftwareItem item)
        => string.IsNullOrWhiteSpace(item.Name) ? item.Id : item.Name;

    /// <summary>
    /// Folds a text for case- and diacritic-insensitive comparison: lowercases invariantly and removes
    /// combining marks (so "Café" and "cafe" compare equal). A string that cannot be normalised falls back to
    /// its lowercased form instead of throwing.
    /// </summary>
    private static string Fold(string text)
    {
        string decomposed;
        try
        {
            decomposed = text.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            return text.ToLowerInvariant();
        }

        var builder = new StringBuilder(decomposed.Length);
        foreach (char character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }
}
