using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

public class PackageBuilderTests
{
    private static SoftwareItem Installed(string id, string? version = "1.0", string source = "winget") => new()
    {
        Id = id,
        InstalledVersion = version is null ? null : SoftwareVersion.Parse(version),
        Source = source,
    };

    private static SoftwareSearchResult Found(string id, string name = "Name", string version = "2.0", string source = "winget")
        => new()
        {
            Id = id,
            Name = name,
            Version = SoftwareVersion.Parse(version),
            Source = source,
        };

    [Fact]
    public void AddInstalled_MapsIdInstalledVersionAndSource()
    {
        var builder = new PackageBuilder();

        int added = builder.AddInstalled([Installed("Git.Git", "2.47.1")]);

        Assert.Equal(1, added);
        PackageRequirement package = Assert.Single(builder.Packages);
        Assert.Equal("Git.Git", package.Id);
        Assert.Equal(SoftwareVersion.Parse("2.47.1"), package.Version);
        Assert.Equal("winget", package.Source);
    }

    [Theory]
    [InlineData("Unknown")]
    [InlineData(null)]
    public void AddInstalled_DoesNotPinAnUnknownInstalledVersion(string? version)
    {
        var builder = new PackageBuilder();

        builder.AddInstalled([Installed("Some.Package", version)]);

        Assert.Null(Assert.Single(builder.Packages).Version);
    }

    [Fact]
    public void AddSearchResults_LeavesTheVersionUnpinnedAndKeepsTheSource()
    {
        var builder = new PackageBuilder();

        int added = builder.AddSearchResults([Found("Store.App", "Store App", "9.9", "msstore")]);

        Assert.Equal(1, added);
        PackageRequirement package = Assert.Single(builder.Packages);
        Assert.Equal("Store.App", package.Id);
        Assert.Null(package.Version);
        Assert.Equal("msstore", package.Source);
    }

    [Fact]
    public void AddingTheSameIdTwice_KeepsTheFirstPickAndReportsNoDuplicate()
    {
        var builder = new PackageBuilder();
        builder.AddInstalled([Installed("Git.Git", "2.47.1")]);

        int added = builder.AddSearchResults([Found("git.git", "Git", "2.48.0")]);

        Assert.Equal(0, added);
        PackageRequirement package = Assert.Single(builder.Packages);
        Assert.Equal("Git.Git", package.Id);
        Assert.Equal(SoftwareVersion.Parse("2.47.1"), package.Version);
    }

    [Fact]
    public void MixingInstalledAndSearchPicks_KeepsBothSourcesInPickOrder()
    {
        var builder = new PackageBuilder();

        builder.AddInstalled([Installed("Git.Git", "2.47.1")]);
        builder.AddSearchResults([Found("7zip.7zip", "7-Zip", "24.09"), Found("Git.Git")]);

        Assert.Equal(new[] { "Git.Git", "7zip.7zip" }, builder.Packages.Select(package => package.Id));
    }

    [Fact]
    public void Add_IgnoresBlankIdsAndTrimsSurroundingSpaces()
    {
        var builder = new PackageBuilder();

        int added = builder.Add(
        [
            new PackageRequirement { Id = "   " },
            new PackageRequirement { Id = "  Keep.Me  " },
        ]);

        Assert.Equal(1, added);
        Assert.Equal("Keep.Me", Assert.Single(builder.Packages).Id);
    }

    [Fact]
    public void Remove_DropsThePickCaseInsensitively_AndFreesTheIdForAPickingAgain()
    {
        var builder = new PackageBuilder();
        builder.AddSearchResults([Found("Git.Git"), Found("7zip.7zip")]);

        Assert.True(builder.Remove("  git.git  "));

        Assert.Equal("7zip.7zip", Assert.Single(builder.Packages).Id);
        Assert.False(builder.Remove("Git.Git"));
        Assert.Equal(1, builder.AddSearchResults([Found("GIT.GIT")]));
    }

    [Fact]
    public void Remove_BlankOrUnknownId_ReturnsFalseAndKeepsThePackage()
    {
        var builder = new PackageBuilder();
        builder.AddSearchResults([Found("Git.Git")]);

        Assert.False(builder.Remove("   "));
        Assert.False(builder.Remove("Unknown.Pkg"));
        Assert.Single(builder.Packages);
    }

    [Fact]
    public void ToManifest_CarriesTheNameAndASnapshotOfThePickedPackages()
    {
        var builder = new PackageBuilder();
        builder.AddInstalled([Installed("Git.Git", "2.47.1")]);

        PackageManifest manifest = builder.ToManifest("Pacote base");

        Assert.Equal("Pacote base", manifest.Name);
        Assert.Equal(1, manifest.SchemaVersion);
        Assert.Equal("Git.Git", Assert.Single(manifest.Packages).Id);

        // The manifest holds a copy: picking more afterwards does not mutate it.
        builder.AddInstalled([Installed("7zip.7zip", "24.09")]);
        Assert.Single(manifest.Packages);
    }
}
