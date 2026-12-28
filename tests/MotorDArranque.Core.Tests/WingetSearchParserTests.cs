using MotorDArranque.Core.Software;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetSearchParserTests
{
    private const string EnglishTable = """
        Name                Id                      Version   Match        Source
        --------------------------------------------------------------------------------
        Git                 Git.Git                 2.48.0                 winget
        GitHub CLI          GitHub.cli              2.63.2    Tag: github  winget
        7-Zip               7zip.7zip               24.09                  msstore
        """;

    private const string PortugueseTableWithoutMatchColumn = """
        Nome                Id                      Versão      Origem
        ----------------------------------------------------------------
        Git                 Git.Git                 2.48.0      winget
        7-Zip               7zip.7zip               24.09       winget
        """;

    [Fact]
    public void Parse_TypicalTable_ReturnsOneResultPerRowWithAllColumns()
    {
        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(EnglishTable);

        Assert.Equal(3, results.Count);

        Assert.Equal("Git.Git", results[0].Id);
        Assert.Equal("Git", results[0].Name);
        Assert.Equal("2.48.0", results[0].Version.Raw);
        Assert.Equal("winget", results[0].Source);

        Assert.Equal("GitHub.cli", results[1].Id);
        Assert.Equal("GitHub CLI", results[1].Name);
        Assert.Equal("2.63.2", results[1].Version.Raw);
        Assert.Equal("winget", results[1].Source);

        Assert.Equal("7zip.7zip", results[2].Id);
        Assert.Equal("7-Zip", results[2].Name);
        Assert.Equal("24.09", results[2].Version.Raw);
        Assert.Equal("msstore", results[2].Source);
    }

    [Fact]
    public void Parse_LocalizedHeaderWithoutMatchColumn_MapsColumnsByLabel()
    {
        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(PortugueseTableWithoutMatchColumn);

        Assert.Equal(2, results.Count);
        Assert.Equal("Git.Git", results[0].Id);
        Assert.Equal("Git", results[0].Name);
        Assert.Equal("2.48.0", results[0].Version.Raw);
        Assert.Equal("winget", results[0].Source);
        Assert.Equal("7zip.7zip", results[1].Id);
    }

    [Fact]
    public void Parse_StripsAnsiEscapesAndSpinnerFrames()
    {
        const string withNoise =
            "\u001B[?25l-\r\\\r|\r/\r" +
            "\u001B[1mName                Id                      Version   Match        Source\u001B[0m\r\n" +
            "--------------------------------------------------------------------------------\r\n" +
            "\u001B[38;5;10mGit                 Git.Git                 2.48.0                 winget\u001B[0m\r\n" +
            "\u001B[?25h";

        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(withNoise);

        SoftwareSearchResult result = Assert.Single(results);
        Assert.Equal("Git.Git", result.Id);
        Assert.Equal("Git", result.Name);
        Assert.Equal("2.48.0", result.Version.Raw);
        Assert.Equal("winget", result.Source);
    }

    [Fact]
    public void Parse_SkipsFooterLinesAndShorterTrailingLines()
    {
        const string withFooter = EnglishTable + "\r\nShowing 3 of 200 results. Refine your search.\r\n3 packages found.";

        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(withFooter);

        Assert.Equal(3, results.Count);
        Assert.DoesNotContain(results, result => result.Id.Contains("results", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_UnrecognizedHeaders_FallsBackToPositionalSplitting()
    {
        const string unknownHeader = """
            Aaa                 Bbb                     Ccc         Ddd
            ----------------------------------------------------------------
            Git                 Git.Git                 2.48.0      winget
            7-Zip               7zip.7zip               24.09       winget
            """;

        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(unknownHeader);

        Assert.Equal(2, results.Count);
        Assert.Equal("Git.Git", results[0].Id);
        Assert.Equal("Git", results[0].Name);
        Assert.Equal("2.48.0", results[0].Version.Raw);
        Assert.Equal("winget", results[0].Source);
    }

    [Fact]
    public void Parse_TwoTablesInOneOutput_RemapsColumnsForTheSecondTable()
    {
        const string twoTables = """
            Name                Id                      Version     Source
            ----------------------------------------------------------------
            Git                 Git.Git                 2.48.0      winget
            Name            Id              Version   Source
            ----------------------------------------
            Store Thing     Store.Thing     1.0.0     msstore
            """;

        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(twoTables);

        Assert.Equal(2, results.Count);
        Assert.Equal("Git.Git", results[0].Id);
        Assert.Equal("winget", results[0].Source);

        Assert.Equal("Store.Thing", results[1].Id);
        Assert.Equal("Store Thing", results[1].Name);
        Assert.Equal("1.0.0", results[1].Version.Raw);
        Assert.Equal("msstore", results[1].Source);
    }

    [Fact]
    public void Parse_EmptyVersionCell_YieldsUnknownVersion()
    {
        const string table = """
            Name                Id                      Version     Source
            ----------------------------------------------------------------
            Winget UI           Some.WingetUI                       winget
            """;

        SoftwareSearchResult result = Assert.Single(WingetSearchParser.Parse(table));

        Assert.Equal("Some.WingetUI", result.Id);
        Assert.Equal("Winget UI", result.Name);
        Assert.False(result.Version.IsKnown);
        Assert.Equal("winget", result.Source);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("No package found matching input criteria.")]
    [InlineData("Name                Id                      Version   Match        Source")]
    public void Parse_NothingToParse_ReturnsEmptyList(string? stdout)
    {
        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(stdout);

        Assert.Empty(results);
    }

    [Fact]
    public void Parse_HeaderOnlyTable_ReturnsEmptyList()
    {
        const string headerOnly = """
            Name                Id                      Version   Match        Source
            --------------------------------------------------------------------------------
            """;

        Assert.Empty(WingetSearchParser.Parse(headerOnly));
    }
}
