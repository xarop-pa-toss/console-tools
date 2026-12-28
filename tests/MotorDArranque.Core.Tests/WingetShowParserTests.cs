using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetShowParserTests
{
    private const string TypicalShowOutput =
        "Found Git [Git.Git]\r\n" +
        "Version: 2.47.1\r\n" +
        "Publisher: The Git Development Community\r\n" +
        "Publisher Url: https://gitforwindows.org/\r\n" +
        "Installer Url: https://github.com/git-for-windows/git/releases/download/v2.47.1.windows.1/Git-2.47.1-64-bit.exe\r\n";

    [Fact]
    public void Parse_TypicalOutput_ExtractsNameAndVersion()
    {
        WingetShowInfo info = WingetShowParser.Parse(TypicalShowOutput);

        Assert.Equal("Git", info.Name);
        Assert.Equal("2.47.1", info.Version.Raw);
        Assert.True(info.Version.IsKnown);
    }

    [Fact]
    public void Parse_StripsAnsiCodesAndSpinnerFrames()
    {
        const string noisy =
            "\u001B[?25l  - \r  \\ \r  | \r  / \r\u001B[2K\u001B[1G" +
            "Found 7-Zip [7zip.7zip]\r" +
            "Version: 24.09\u001B[0m\r" +
            "Publisher: Igor Pavlov\r";

        WingetShowInfo info = WingetShowParser.Parse(noisy, "7zip.7zip");

        Assert.Equal("7-Zip", info.Name);
        Assert.Equal("24.09", info.Version.Raw);
    }

    [Fact]
    public void Parse_ExpectedId_FindsHeaderInLocalizedOutput()
    {
        const string localized = "Encontrado Git [Git.Git]\r\nVersão: 2.47.1\r\nEditora: The Git Development Community\r\n";

        WingetShowInfo info = WingetShowParser.Parse(localized, "Git.Git");

        Assert.Equal("Git", info.Name);
        Assert.Equal("2.47.1", info.Version.Raw);
    }

    [Fact]
    public void Parse_ExpectedId_PrefersMatchingBracketOverOtherPackages()
    {
        const string output =
            "Found Other [Other.Pkg]\r\nVersion: 9.9.9\r\n" +
            "Found Git [Git.Git]\r\nVersion: 2.47.1\r\n";

        WingetShowInfo info = WingetShowParser.Parse(output, "Git.Git");

        Assert.Equal("Git", info.Name);
        Assert.Equal("2.47.1", info.Version.Raw);
    }

    [Fact]
    public void Parse_MissingVersion_ReturnsUnknownVersion()
    {
        const string output = "Found Git [Git.Git]\r\nPublisher: The Git Development Community\r\n";

        WingetShowInfo info = WingetShowParser.Parse(output, "Git.Git");

        Assert.Equal("Git", info.Name);
        Assert.NotNull(info.Version);
        Assert.False(info.Version.IsKnown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n  ")]
    public void Parse_EmptyOutput_ReturnsEmptyInfo(string? output)
    {
        WingetShowInfo info = WingetShowParser.Parse(output);

        Assert.Null(info.Name);
        Assert.False(info.Version.IsKnown);
    }

    [Fact]
    public void Parse_WithoutHeader_StillExtractsVersion()
    {
        WingetShowInfo info = WingetShowParser.Parse("Version: 1.2.3\r\n");

        Assert.Null(info.Name);
        Assert.Equal("1.2.3", info.Version.Raw);
    }

    [Fact]
    public void Parse_IgnoresOtherVersionLabelsAndEmptyVersionValues()
    {
        const string output =
            "Found Tool [Vendor.Tool]\r\n" +
            "Installer Version: 5.0\r\n" +
            "Version:   \r\n" +
            "Version: 3.4.5-beta\r\n";

        WingetShowInfo info = WingetShowParser.Parse(output, "Vendor.Tool");

        Assert.Equal("Tool", info.Name);
        Assert.Equal("3.4.5-beta", info.Version.Raw);
    }

    [Fact]
    public void Parse_ExpectedIdThatDoesNotMatch_LeavesNameNull()
    {
        WingetShowInfo info = WingetShowParser.Parse(TypicalShowOutput, "Other.Package");

        Assert.Null(info.Name);
        Assert.Equal("2.47.1", info.Version.Raw);
    }
}
