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
