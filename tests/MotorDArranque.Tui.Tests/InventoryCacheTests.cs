using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

public class InventoryCacheTests
{
    private static readonly DateTimeOffset Captured = new(2026, 12, 28, 14, 30, 0, TimeSpan.Zero);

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

    private static InventoryCache CreateCache(string path)
        => new(path, NullLogger<InventoryCache>.Instance);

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
}
