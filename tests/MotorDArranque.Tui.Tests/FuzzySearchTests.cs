using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the pure fuzzy matcher: subsequence match over name and id, ranking bonuses, case and diacritic
/// insensitivity, deterministic tie-breaks, empty query passthrough and no-match emptiness.
/// </summary>
public class FuzzySearchTests
{
    private static SoftwareItem Item(
        string id,
        string name = "",
        string source = "winget",
        bool installedByWingetOrStore = false,
        bool hasUpdate = false) => new()
    {
        Id = id,
        Name = name,
        Source = source,
        InstalledByWingetOrStore = installedByWingetOrStore,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        AvailableVersion = SoftwareVersion.Parse(hasUpdate ? "2.0" : "1.0"),
    };

    // ---------------------------------------------------------------- empty query / no match

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void Filter_EmptyOrWhitespaceQuery_ReturnsTheInputUnchangedInOriginalOrder(string query)
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Z.Id", "Zeta"),
            Item("A.Id", "Alpha"),
            Item("M.Id", "Mike"),
        ];

        IReadOnlyList<SoftwareItem> result = FuzzySearch.Filter(items, query);

        Assert.Same(items, result);
        Assert.Equal(new[] { "Z.Id", "A.Id", "M.Id" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Filter_NoMatch_ReturnsEmpty()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Git.Git", "Git"),
            Item("7zip.7zip", "7-Zip"),
        ];

        Assert.Empty(FuzzySearch.Filter(items, "zzzz"));
    }

    [Fact]
    public void Filter_NullQuery_ReturnsTheInputUnchanged()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Git.Git", "Git")];

        Assert.Same(items, FuzzySearch.Filter(items, null));
    }

    // ---------------------------------------------------------------- matching

    [Fact]
    public void Filter_MatchesASubsequenceOfTheName_CaseInsensitively()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("GitHub.Desktop", "GitHub Desktop"),
            Item("7zip.7zip", "7-Zip"),
        ];

        IReadOnlyList<SoftwareItem> result = FuzzySearch.Filter(items, "gthb");

        Assert.Equal("GitHub.Desktop", Assert.Single(result).Id);
    }

    [Fact]
    public void Filter_IsCaseInsensitiveInBothDirections()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Some.App", "Notepad Plus")];

        Assert.Single(FuzzySearch.Filter(items, "NOTEPAD"));
        Assert.Single(FuzzySearch.Filter(items, "notepad"));
        Assert.Single(FuzzySearch.Filter(items, "NoTePaD"));
    }

    [Fact]
    public void Filter_MatchesTheId_WhenTheNameDoesNot()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Git.Git", "Git"),
            Item("7zip.7zip", "7-Zip"),
        ];

        SoftwareItem single = Assert.Single(FuzzySearch.Filter(items, "7zip"));

        Assert.Equal("7zip.7zip", single.Id);
    }

    [Fact]
    public void Filter_ItemWithBlankName_IsMatchedById()
    {
        IReadOnlyList<SoftwareItem> items = [Item("7zip.7zip", name: string.Empty)];

        SoftwareItem single = Assert.Single(FuzzySearch.Filter(items, "7zip"));

        Assert.Equal("7zip.7zip", single.Id);
    }

    [Fact]
    public void Filter_TrimsTheQuery()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Git.Git", "Git")];

        Assert.Single(FuzzySearch.Filter(items, "  git  "));
    }

    [Fact]
    public void Matches_EmptyQuery_IsTrueForEveryItem_AndNoMatchIsFalse()
    {
        SoftwareItem item = Item("Git.Git", "Git");

        Assert.True(FuzzySearch.Matches(item, null));
        Assert.True(FuzzySearch.Matches(item, "  "));
        Assert.True(FuzzySearch.Matches(item, "git"));
        Assert.False(FuzzySearch.Matches(item, "zzz"));
    }

    // ---------------------------------------------------------------- diacritics

    [Fact]
    public void Score_IsDiacriticInsensitive_InBothDirections()
    {
        Assert.NotNull(FuzzySearch.Score("Café Ação", "cafe acao"));
        Assert.NotNull(FuzzySearch.Score("Cafe Acao", "café ação"));
        Assert.Null(FuzzySearch.Score("Café", "zzz"));
    }

    [Fact]
    public void Filter_MatchesDiacriticInsensitiveNames()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Acao.App", "Ação Total"),
            Item("Other.App", "Something Else"),
        ];

        SoftwareItem single = Assert.Single(FuzzySearch.Filter(items, "acao"));

        Assert.Equal("Acao.App", single.Id);
    }

    // ---------------------------------------------------------------- ranking

    [Fact]
    public void Score_RanksExactAbovePrefixAboveWordStartAboveLateContiguous()
    {
        int exact = FuzzySearch.Score("Git", "git")!.Value;
        int prefix = FuzzySearch.Score("GitHub Desktop", "git")!.Value;
        int wordStart = FuzzySearch.Score("Get It Together", "git")!.Value;
        int lateContiguous = FuzzySearch.Score("Elegit", "git")!.Value;

        Assert.True(exact > prefix, $"exact {exact} should beat prefix {prefix}");
        Assert.True(prefix > wordStart, $"prefix {prefix} should beat word-start {wordStart}");
        Assert.True(wordStart > lateContiguous, $"word-start {wordStart} should beat late contiguous {lateContiguous}");
    }

    [Fact]
    public void Score_ContiguousRunBeatsScatteredCharactersAtTheSamePositions()
    {
        int contiguous = FuzzySearch.Score("Xgit", "git")!.Value;
        int scattered = FuzzySearch.Score("Xgxxxixxt", "git")!.Value;

        Assert.True(contiguous > scattered, $"contiguous {contiguous} should beat scattered {scattered}");
    }

    [Fact]
    public void Score_WordStartBeatsAMatchInTheMiddleOfAWord()
    {
        int wordStart = FuzzySearch.Score("Get It Together", "git")!.Value;
        int inWord = FuzzySearch.Score("Elegit", "git")!.Value;

        Assert.True(wordStart > inWord, $"word-start {wordStart} should beat in-word {inWord}");
    }

    [Fact]
    public void Filter_OrdersMatchesBestScoreFirst()
    {
        var items = new List<SoftwareItem>
        {
            Item("Late.Elegit", "Elegit"),
            Item("Words.GetItTogether", "Get It Together"),
            Item("Prefix.GitHub", "GitHub Desktop"),
            Item("Exact.Git", "Git"),
        };

        IReadOnlyList<SoftwareItem> result = FuzzySearch.Filter(items, "git");

        Assert.Equal(
            new[] { "Exact.Git", "Prefix.GitHub", "Words.GetItTogether", "Late.Elegit" },
            result.Select(item => item.Id));
    }

    [Fact]
    public void Filter_BestOfNameAndIdScoreWins()
    {
        // The name matches poorly (scattered), the id is an exact prefix match; the id score ranks it.
        IReadOnlyList<SoftwareItem> items =
        [
            Item("git.tool", "Giant Igloo Table"),
            Item("Other.App", "Other Application"),
        ];

        SoftwareItem single = Assert.Single(FuzzySearch.Filter(items, "git"));

        Assert.Equal("git.tool", single.Id);
    }

    // ---------------------------------------------------------------- deterministic tie-breaks

    [Fact]
    public void Filter_EqualScores_BreakTiesByNameThenId()
    {
        // "Ax" and "Bx" both match "x" at index 1 with no word-start, contiguous or prefix bonus.
        IReadOnlyList<SoftwareItem> items =
        [
            Item("b.id", "Bx"),
            Item("a.id", "Ax"),
        ];

        IReadOnlyList<SoftwareItem> result = FuzzySearch.Filter(items, "x");

        Assert.Equal(new[] { "a.id", "b.id" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Filter_EqualScoresAndNames_BreakTiesById()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("z.id", "Same"),
            Item("a.id", "Same"),
        ];

        IReadOnlyList<SoftwareItem> result = FuzzySearch.Filter(items, "same");

        Assert.Equal(new[] { "a.id", "z.id" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Filter_IsDeterministic_RegardlessOfInputOrder()
    {
        List<SoftwareItem> forward =
        [
            Item("Exact.Git", "Git"),
            Item("Prefix.GitHub", "GitHub Desktop"),
            Item("Words.GetItTogether", "Get It Together"),
        ];
        List<SoftwareItem> reversed = [.. forward.AsEnumerable().Reverse()];

        Assert.Equal(
            FuzzySearch.Filter(forward, "git").Select(item => item.Id),
            FuzzySearch.Filter(reversed, "git").Select(item => item.Id));
    }

    // ---------------------------------------------------------------- composition with InventoryFilter

    [Fact]
    public void Search_ComposesWithTheViewFilter_AndNeverResurrectsHiddenItems()
    {
        IReadOnlyList<SoftwareItem> snapshot =
        [
            Item("Proven.Git", "Git", installedByWingetOrStore: true, hasUpdate: true),
            Item("Unproven.Git", "Git Unofficial", source: "winget", installedByWingetOrStore: false, hasUpdate: true),
            Item("Proven.Zip", "7-Zip", installedByWingetOrStore: true),
        ];
        InventoryFilterResult filtered = InventoryFilter.Apply(
            snapshot,
            InventoryFilterMode.InstalledByWingetOrStore,
            hasAvailableUpdatesOnly: false);

        IReadOnlyList<SoftwareItem> searched = FuzzySearch.Filter(filtered.Items, "git");

        Assert.Equal("Proven.Git", Assert.Single(searched).Id);
    }

    [Fact]
    public void Search_AfterTheUpdatesToggle_OnlySeesTheUpdatableVisibleItems()
    {
        IReadOnlyList<SoftwareItem> snapshot =
        [
            Item("Proven.Git", "Git", installedByWingetOrStore: true, hasUpdate: true),
            Item("Proven.Zip", "7-Zip", installedByWingetOrStore: true),
        ];
        InventoryFilterResult filtered = InventoryFilter.Apply(
            snapshot,
            InventoryFilterMode.InstalledByWingetOrStore,
            hasAvailableUpdatesOnly: true);

        IReadOnlyList<SoftwareItem> matches = FuzzySearch.Filter(filtered.Items, "zip");
        IReadOnlyList<SoftwareItem> gitMatches = FuzzySearch.Filter(filtered.Items, "git");

        Assert.Empty(matches);
        Assert.Equal("Proven.Git", Assert.Single(gitMatches).Id);
    }
}
