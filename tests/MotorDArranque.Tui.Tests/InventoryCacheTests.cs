using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Winget;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

public class InventoryCacheTests
{
    private static readonly DateTimeOffset Captured = new(2026, 12, 28, 14, 30, 0, TimeSpan.Zero);

    private sealed class FakeMarkerSource(params WingetInstallMarker[] markers) : IWingetInstallMarkerSource
    {
        public int ReadCount { get; private set; }

        public IReadOnlyList<WingetInstallMarker> ReadMarkers()
        {
            ReadCount++;
            return markers;
        }
    }

    private static SoftwareState Snapshot() => new()
    {
        ToolId = "winget",
        CapturedAt = Captured,
        Items =
        [
            new SoftwareItem
            {
                Id = "Git.Git",
                Name = "Git",
                InstalledVersion = SoftwareVersion.Parse("2.47.1"),
                AvailableVersion = SoftwareVersion.Parse("2.48.0"),
                Source = "winget",
            },
            new SoftwareItem
            {
                Id = "Store.App",
                InstalledVersion = SoftwareVersion.Unknown,
                Source = "msstore",
            },
        ],
    };

    private static InventoryCache CreateCache(string path, IWingetInstallMarkerSource? markers = null)
        => new(path, NullLogger<InventoryCache>.Instance, markers);

    [Fact]
    public void SaveThenGetState_RoundTripsTheWholeSnapshotThroughTheFile()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "inventory-cache.json");

        CreateCache(path).Save(Snapshot());
        SoftwareState? loaded = CreateCache(path).GetState();

        Assert.NotNull(loaded);
        Assert.Equal("winget", loaded!.ToolId);
        Assert.Equal(Captured, loaded.CapturedAt);
        Assert.Equal(2, loaded.Items.Count);

        SoftwareItem git = loaded.Items[0];
        Assert.Equal("Git.Git", git.Id);
        Assert.Equal("Git", git.Name);
        Assert.Equal("2.47.1", git.InstalledVersion!.Raw);
        Assert.Equal("2.48.0", git.AvailableVersion!.Raw);
        Assert.True(git.UpdateAvailable);
        Assert.Equal("winget", git.Source);

        Assert.Equal("Store.App", loaded.Items[1].Id);
        Assert.False(loaded.Items[1].InstalledVersion!.IsKnown);
        Assert.Equal("msstore", loaded.Items[1].Source);
    }

    [Fact]
    public void GetState_WithoutACacheFile_ReturnsNull()
    {
        using var temp = new TempDirectory();

        Assert.Null(CreateCache(Path.Combine(temp.Path, "missing.json")).GetState());
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{ \"Items\": null }")]
    [InlineData("null")]
    public void GetState_WithACorruptCacheFile_ReturnsNullWithoutThrowing(string content)
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "corrupt.json");
        File.WriteAllText(path, content);

        SoftwareState? state = CreateCache(path).GetState();

        Assert.Null(state);
    }

    [Fact]
    public void Save_WhenTheFileCannotBeWritten_KeepsTheSnapshotInMemory()
    {
        using var temp = new TempDirectory();
        string blocker = Path.Combine(temp.Path, "blocker");
        File.WriteAllText(blocker, "a file where a directory would have to be");

        // The directory under the blocker cannot be created, so the write fails on a real IO path.
        var cache = CreateCache(Path.Combine(blocker, "cache.json"));
        SoftwareState snapshot = Snapshot();

        Exception? thrown = Record.Exception(() => cache.Save(snapshot));

        Assert.Null(thrown);
        Assert.Same(snapshot, cache.GetState());
    }

    [Fact]
    public void Save_ReplacesTheSnapshotExposedByGetState()
    {
        using var temp = new TempDirectory();
        var cache = CreateCache(Path.Combine(temp.Path, "inventory-cache.json"));
        SoftwareState first = Snapshot();
        SoftwareState second = Snapshot() with { CapturedAt = Captured.AddHours(1), Items = [] };

        cache.Save(first);
        cache.Save(second);

        Assert.Same(second, cache.GetState());
    }

    // ---------------------------------------------------------------- provenance on cached load

    [Fact]
    public void GetState_RecomputesProvenanceFromTheInstallMarkers_NotFromTheStaleFileFlags()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "inventory-cache.json");
        CreateCache(path).Save(Snapshot());

        var markers = new FakeMarkerSource(new WingetInstallMarker { PackageIdentifier = "Git.Git" });
        SoftwareState? loaded = CreateCache(path, markers).GetState();

        Assert.NotNull(loaded);
        Assert.Equal(1, markers.ReadCount);
        Assert.True(Assert.Single(loaded!.Items, item => item.Id == "Git.Git").InstalledByWingetOrStore);
        Assert.True(Assert.Single(loaded.Items, item => item.Id == "Store.App").InstalledByWingetOrStore);
    }

    [Fact]
    public void GetState_WithALegacySnapshotWithoutProvenance_RecomputesItInsteadOfShowingZeroProvenItems()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "legacy-cache.json");

        // Written before InstalledByWingetOrStore existed: the field is absent, so it would deserialize false.
        File.WriteAllText(path, """
            {
              "ToolId": "winget",
              "CapturedAt": "2026-12-28T14:30:00+00:00",
              "Items": [
                { "Id": "Git.Git", "InstalledVersion": "2.47.1", "Source": "winget" },
                { "Id": "7zip.7zip", "InstalledVersion": "24.09", "Source": "winget" },
                { "Id": "Store.App", "InstalledVersion": "1.0.0", "Source": "msstore" }
              ]
            }
            """);

        var markers = new FakeMarkerSource(new WingetInstallMarker
        {
            InstallSource = @"C:\Temp\WinGet\Git.Git.2.47.1\",
        });
        SoftwareState? loaded = CreateCache(path, markers).GetState();

        Assert.NotNull(loaded);
        Assert.Equal(3, loaded!.Items.Count);
        Assert.True(Assert.Single(loaded.Items, item => item.Id == "Git.Git").InstalledByWingetOrStore);
        Assert.False(Assert.Single(loaded.Items, item => item.Id == "7zip.7zip").InstalledByWingetOrStore);
        Assert.True(Assert.Single(loaded.Items, item => item.Id == "Store.App").InstalledByWingetOrStore);
    }

    [Fact]
    public void GetState_WithoutAMarkerSource_StillMarksTheStoreSourceProven()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "inventory-cache.json");
        CreateCache(path).Save(Snapshot());

        SoftwareState? loaded = CreateCache(path).GetState();

        Assert.NotNull(loaded);
        Assert.False(Assert.Single(loaded!.Items, item => item.Id == "Git.Git").InstalledByWingetOrStore);
        Assert.True(Assert.Single(loaded.Items, item => item.Id == "Store.App").InstalledByWingetOrStore);
    }

    [Fact]
    public void SaveThenGetState_RoundTripsTheProvenanceFlagInTheFile()
    {
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "inventory-cache.json");
        SoftwareState snapshot = Snapshot() with
        {
            Items = [new SoftwareItem { Id = "Git.Git", InstalledVersion = SoftwareVersion.Parse("1.0"), Source = "winget", InstalledByWingetOrStore = true }],
        };

        CreateCache(path).Save(snapshot);

        Assert.Contains("\"InstalledByWingetOrStore\":true", File.ReadAllText(path));
    }

    // ---------------------------------------------------------------- scoped (partially resolved) snapshots

    [Fact]
    public void SaveThenGetState_KeepsAPartiallyResolvedScopedSnapshot_WithTheUncheckedPackagesUnresolved()
    {
        // What a load scoped to "installed by WinGet/Store" produces: the full export is kept, only the proven
        // packages were looked up, the rest have no available version at all.
        using var temp = new TempDirectory();
        string path = Path.Combine(temp.Path, "inventory-cache.json");
        SoftwareState scoped = Snapshot() with
        {
            Items =
            [
                new SoftwareItem
                {
                    Id = "Git.Git",
                    Name = "Git",
                    InstalledVersion = SoftwareVersion.Parse("2.47.1"),
                    AvailableVersion = SoftwareVersion.Parse("2.48.0"),
                    Source = "winget",
                    InstalledByWingetOrStore = true,
                },
                new SoftwareItem
                {
                    Id = "7zip.7zip",
                    InstalledVersion = SoftwareVersion.Parse("24.09"),
                    Source = "winget",
                },
            ],
        };

        CreateCache(path).Save(scoped);
        SoftwareState? loaded = CreateCache(path, new FakeMarkerSource(
            new WingetInstallMarker { PackageIdentifier = "Git.Git" })).GetState();

        Assert.NotNull(loaded);
        Assert.Equal(2, loaded!.Items.Count);

        SoftwareItem checkedItem = Assert.Single(loaded.Items, item => item.Id == "Git.Git");
        Assert.Equal("2.48.0", checkedItem.AvailableVersion!.Raw);
        Assert.True(checkedItem.UpdateAvailable);

        // Unchecked stays unchecked: no available version, no name, no update claim, provenance not invented.
        SoftwareItem uncheckedItem = Assert.Single(loaded.Items, item => item.Id == "7zip.7zip");
        Assert.Null(uncheckedItem.AvailableVersion);
        Assert.Equal(string.Empty, uncheckedItem.Name);
        Assert.False(uncheckedItem.UpdateAvailable);
        Assert.False(uncheckedItem.InstalledByWingetOrStore);
        Assert.True(uncheckedItem.IsInstalled);
    }
}
