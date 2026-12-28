using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

public class ManifestFileTests
{
    [Fact]
    public void SerializeThenParse_RoundTripsPackagesVersionsAndSources()
    {
        var manifest = new PackageManifest
        {
            Name = "winget-export",
            Packages =
            [
                new PackageRequirement { Id = "Git.Git", Version = SoftwareVersion.Parse("2.47.1"), Source = "winget" },
                new PackageRequirement { Id = "7zip.7zip" },
            ],
        };

        OperationResult<PackageManifest> parsed = ManifestFile.Parse(ManifestFile.Serialize(manifest));

        Assert.True(parsed.IsSuccess);
        PackageManifest? copy = parsed.Value;
        Assert.NotNull(copy);
        Assert.Equal("winget-export", copy!.Name);
        Assert.Equal(2, copy.Packages.Count);
        Assert.Equal("Git.Git", copy.Packages[0].Id);
        Assert.Equal(SoftwareVersion.Parse("2.47.1"), copy.Packages[0].Version);
        Assert.Equal("winget", copy.Packages[0].Source);
        Assert.Equal("7zip.7zip", copy.Packages[1].Id);
        Assert.Null(copy.Packages[1].Version);
    }

    [Fact]
    public void Parse_AcceptsRawWingetExportFile()
    {
        const string wingetExport = """
            {
              "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
              "CreationDate": "2026-12-28T10:00:00.000-00:00",
              "Sources": [
                {
                  "Packages": [
                    { "PackageIdentifier": "Git.Git", "Version": "2.47.1" },
                    { "PackageIdentifier": "No.Version" }
                  ],
                  "SourceDetails": {
                    "Argument": "https://cdn.winget.microsoft.com/cache",
                    "Identifier": "Microsoft.Winget.Source_8wekyb3d8bbwe",
                    "Name": "winget",
                    "Type": "Microsoft.PreIndexed.Package"
                  }
                }
              ]
            }
            """;

        OperationResult<PackageManifest> parsed = ManifestFile.Parse(wingetExport);

        Assert.True(parsed.IsSuccess);
        PackageManifest? manifest = parsed.Value;
        Assert.NotNull(manifest);
        Assert.Equal(2, manifest!.Packages.Count);
        Assert.Equal("Git.Git", manifest.Packages[0].Id);
        Assert.Equal(SoftwareVersion.Parse("2.47.1"), manifest.Packages[0].Version);
        Assert.Equal("winget", manifest.Packages[0].Source);
        Assert.Equal("No.Version", manifest.Packages[1].Id);
        Assert.Null(manifest.Packages[1].Version);
    }

    [Fact]
    public void FileNameFor_BuildsALowerCaseSlugWithTimestamp()
    {
        string fileName = ManifestFile.FileNameFor("Pacote Base (Escritório)", new DateTime(2026, 12, 28, 14, 30, 5));

        Assert.Equal("package-pacote-base-escritório-20261228-143005.json", fileName);
    }

    [Fact]
    public void FileNameFor_ReplacesPathCharactersAndDots()
    {
        string fileName = ManifestFile.FileNameFor("..\\evil/name:1", new DateTime(2026, 1, 2, 3, 4, 5));

        Assert.Equal("package-evil-name-1-20260102-030405.json", fileName);
        Assert.Equal(fileName, Path.GetFileName(fileName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("...")]
    public void FileNameFor_FallsBackToTheDefaultSlug(string? name)
    {
        string fileName = ManifestFile.FileNameFor(name, new DateTime(2026, 12, 28, 14, 30, 0));

        Assert.Equal("package-pacote-20261228-143000.json", fileName);
    }

    [Fact]
    public void SerializeThenParse_RoundTripsAManifestBuiltFromPicks()
    {
        var builder = new PackageBuilder();
        builder.AddInstalled([new SoftwareItem { Id = "Git.Git", InstalledVersion = SoftwareVersion.Parse("2.47.1"), Source = "winget" }]);
        builder.AddSearchResults([new SoftwareSearchResult { Id = "Store.App", Source = "msstore" }]);

        OperationResult<PackageManifest> parsed = ManifestFile.Parse(ManifestFile.Serialize(builder.ToManifest("pick")));

        Assert.True(parsed.IsSuccess);
        Assert.Equal("pick", parsed.Value!.Name);
        Assert.Equal(2, parsed.Value.Packages.Count);
        Assert.Equal("2.47.1", parsed.Value.Packages[0].Version!.Raw);
        Assert.Null(parsed.Value.Packages[1].Version);
        Assert.Equal("msstore", parsed.Value.Packages[1].Source);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Parse_EmptyInput_ReturnsParseError(string? json)
    {
        OperationResult<PackageManifest> parsed = ManifestFile.Parse(json);

        Assert.False(parsed.IsSuccess);
        Assert.Equal(OperationErrorCode.ParseError, parsed.Error!.Code);
    }

    [Fact]
    public void Parse_InvalidJson_ReturnsParseError()
    {
        OperationResult<PackageManifest> parsed = ManifestFile.Parse("{ not json");

        Assert.False(parsed.IsSuccess);
        Assert.Equal(OperationErrorCode.ParseError, parsed.Error!.Code);
    }

    [Fact]
    public void Parse_JsonArray_ReturnsParseError()
    {
        OperationResult<PackageManifest> parsed = ManifestFile.Parse("[1, 2, 3]");

        Assert.False(parsed.IsSuccess);
        Assert.Equal(OperationErrorCode.ParseError, parsed.Error!.Code);
    }

    [Fact]
    public void Parse_WingetExportWithInvalidJson_ReturnsParseError()
    {
        // Has the winget export's "Sources" property but the packages are malformed.
        const string broken = """{ "Sources": "not-an-array" }""";

        OperationResult<PackageManifest> parsed = ManifestFile.Parse(broken);

        Assert.False(parsed.IsSuccess);
        Assert.Equal(OperationErrorCode.ParseError, parsed.Error!.Code);
    }
}
