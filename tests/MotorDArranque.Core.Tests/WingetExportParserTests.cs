using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetExportParserTests
{
    private const string TypicalExportJson = """
        {
          "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
          "CreationDate": "2026-12-28T10:00:00.000-08:00",
          "Sources": [
            {
              "Packages": [
                { "PackageIdentifier": "7zip.7zip", "Version": "24.09" },
                { "PackageIdentifier": "Git.Git", "Version": "2.47.1" }
              ],
              "SourceDetails": {
                "Argument": "https://cdn.winget.microsoft.com/cache",
                "Identifier": "Microsoft.Winget.Source_8wekyb3d8bbwe",
                "Name": "winget",
                "Type": "Microsoft.PreIndexed.Package"
              }
            },
            {
              "Packages": [
                { "PackageIdentifier": "Microsoft.WindowsTerminal", "Version": "1.21.3231.0" }
              ],
              "SourceDetails": {
                "Argument": "https://storeedgefd.dsx.mp.microsoft.com/v9.0",
                "Identifier": "StoreEdgeFD",
                "Name": "msstore",
                "Type": "Microsoft.Rest"
              }
            }
          ]
        }
        """;

    [Fact]
    public void Parse_TypicalExport_ReturnsInstalledItemsPerSource()
    {
        var result = WingetExportParser.Parse(TypicalExportJson);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.NotNull(result.Value);
        IReadOnlyList<SoftwareItem> items = result.Value!;
        Assert.Equal(3, items.Count);

        Assert.Equal("7zip.7zip", items[0].Id);
        Assert.Equal("24.09", items[0].InstalledVersion!.Raw);
        Assert.Equal("winget", items[0].Source);
        Assert.True(items[0].IsInstalled);
        Assert.Equal(string.Empty, items[0].Name);
        Assert.Null(items[0].AvailableVersion);
        Assert.False(items[0].UpdateAvailable);

        Assert.Equal("Git.Git", items[1].Id);
        Assert.Equal("2.47.1", items[1].InstalledVersion!.Raw);
        Assert.Equal("winget", items[1].Source);

        Assert.Equal("Microsoft.WindowsTerminal", items[2].Id);
        Assert.Equal("1.21.3231.0", items[2].InstalledVersion!.Raw);
        Assert.Equal("msstore", items[2].Source);
    }

    [Theory]
    [InlineData("""{"Sources":[]}""")]
    [InlineData("""{"$schema":"x","Sources":[{"Packages":[],"SourceDetails":{"Name":"winget"}}]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"Sources":null}""")]
    public void Parse_EmptyOrMinimalDocument_ReturnsSuccessWithEmptyList(string json)
    {
        var result = WingetExportParser.Parse(json);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("42")]
    public void Parse_InvalidJson_ReturnsParseErrorWithoutThrowing(string? json)
    {
        var result = WingetExportParser.Parse(json);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.ParseError, result.Error!.Code);
        Assert.False(string.IsNullOrWhiteSpace(result.Error.Message));
    }

    [Theory]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":"Some.Pkg"}],"SourceDetails":{"Name":"winget"}}]}""")]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":"Some.Pkg","Version":""}],"SourceDetails":{"Name":"winget"}}]}""")]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":"Some.Pkg","Version":"Unknown"}],"SourceDetails":{"Name":"winget"}}]}""")]
    [InlineData("""{"Sources":[{"Packages":[{"PackageIdentifier":"Some.Pkg","Version":"unknown"}],"SourceDetails":{"Name":"winget"}}]}""")]
    public void Parse_MissingOrUnknownVersion_IsInstalledWithUnknownVersion(string json)
    {
        var result = WingetExportParser.Parse(json);

        Assert.True(result.IsSuccess);
        SoftwareItem item = Assert.Single(result.Value!);
        Assert.Equal("Some.Pkg", item.Id);
        Assert.NotNull(item.InstalledVersion);
        Assert.False(item.InstalledVersion!.IsKnown);
        Assert.True(item.IsInstalled);
        Assert.Null(item.AvailableVersion);
        Assert.False(item.UpdateAvailable);
    }

    [Fact]
    public void Parse_SkipsEntriesWithoutIdentifier_AndToleratesCasingAndNulls()
    {
        const string json = """
            {
              "sources": [
                null,
                { "packages": null },
                {
                  "packages": [
                    null,
                    { "Version": "1.0" },
                    { "packageidentifier": "   ", "Version": "1.0" },
                    { "packageidentifier": "  Keep.Me  ", "version": " 2.0-beta ", "extra": "ignored" }
                  ],
                  "sourcedetails": { "name": "  winget  " }
                }
              ]
            }
            """;

        var result = WingetExportParser.Parse(json);

        Assert.True(result.IsSuccess);
        SoftwareItem item = Assert.Single(result.Value!);
        Assert.Equal("Keep.Me", item.Id);
        Assert.Equal("2.0-beta", item.InstalledVersion!.Raw);
        Assert.Equal("winget", item.Source);
    }

    [Fact]
    public void Parse_HandlesBomAndTrailingCommas()
    {
        const string json = """
            {
              "Sources": [
                {
                  "Packages": [
                    { "PackageIdentifier": "Git.Git", "Version": "2.47.1" },
                  ],
                  "SourceDetails": { "Name": "winget" },
                },
              ],
            }
            """;

        var result = WingetExportParser.Parse("\uFEFF" + json);

        Assert.True(result.IsSuccess);
        SoftwareItem item = Assert.Single(result.Value!);
        Assert.Equal("Git.Git", item.Id);
        Assert.Equal("2.47.1", item.InstalledVersion!.Raw);
    }
}
