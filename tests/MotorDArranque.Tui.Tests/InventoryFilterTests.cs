using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

public class InventoryFilterTests
{
    private static SoftwareItem Item(
        string id,
        string source = "winget",
        bool installedByWingetOrStore = false,
        bool hasUpdate = false) => new()
    {
        Id = id,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        AvailableVersion = hasUpdate ? SoftwareVersion.Parse("2.0") : SoftwareVersion.Parse("1.0"),
        Source = source,
        InstalledByWingetOrStore = installedByWingetOrStore,
    };

    private static readonly SoftwareItem ProvenNoUpdate = Item("Proven.NoUpdate", installedByWingetOrStore: true);
    private static readonly SoftwareItem ProvenWithUpdate = Item("Proven.Update", installedByWingetOrStore: true, hasUpdate: true);
    private static readonly SoftwareItem UnprovenWithUpdate = Item("Unproven.Update", hasUpdate: true);
    private static readonly SoftwareItem StoreProven = Item("Store.App", source: "msstore", installedByWingetOrStore: true);
    private static readonly SoftwareItem ForeignSource = Item("Other.App", source: "contoso");
    private static readonly SoftwareItem EmptySource = Item("Unknown.Source", source: string.Empty);

    private static IReadOnlyList<SoftwareItem> AllItems() =>
    [
        ProvenNoUpdate,
        ProvenWithUpdate,
        UnprovenWithUpdate,
        StoreProven,
        ForeignSource,
        EmptySource,
    ];

    // ---------------------------------------------------------------- defaults

    [Fact]
    public void ViewOptions_DefaultToInstalledByWingetOrStore_AndUpdatesToggleOff()
    {
        var options = new InventoryViewOptions();

        Assert.Equal(InventoryFilterMode.InstalledByWingetOrStore, options.Mode);
        Assert.False(options.HasAvailableUpdatesOnly);
    }

    // ---------------------------------------------------------------- Installed by WinGet/Store

    [Fact]
    public void Apply_InstalledMode_KeepsOnlyItemsProvenInstalledByWingetOrStore()
    {
        InventoryFilterResult result = InventoryFilter.Apply(AllItems(), InventoryFilterMode.InstalledByWingetOrStore, false);

        Assert.Equal(
            new[] { "Proven.NoUpdate", "Proven.Update", "Store.App" },
            result.Items.Select(item => item.Id));
        Assert.Equal(6, result.Total);
        Assert.Equal(3, result.Hidden);
    }

    [Fact]
    public void Apply_InstalledMode_DoesNotFallBackToTheWingetSource()
    {
        // "winget" source only means the id matches a catalog package; provenance is the marker rule.
        IReadOnlyList<SoftwareItem> items = [Item("Git.Git", source: "winget", installedByWingetOrStore: false)];

        InventoryFilterResult result = InventoryFilter.Apply(items, InventoryFilterMode.InstalledByWingetOrStore, false);

        Assert.Empty(result.Items);
        Assert.Equal(1, result.Hidden);
    }

    // ---------------------------------------------------------------- Managed by WinGet/Store

    [Theory]
    [InlineData("winget")]
    [InlineData("msstore")]
    [InlineData("  WINGET  ")]
    public void Apply_ManagedMode_KeepsOnlyWingetAndStoreSources(string source)
    {
        IReadOnlyList<SoftwareItem> items = [Item("Match.App", source: source)];

        InventoryFilterResult result = InventoryFilter.Apply(items, InventoryFilterMode.ManagedByWingetOrStore, false);

        Assert.Single(result.Items);
        Assert.Equal(0, result.Hidden);
    }

    [Fact]
    public void Apply_ManagedMode_KeepsWingetAndStoreSourcesRegardlessOfProvenance()
    {
        InventoryFilterResult result = InventoryFilter.Apply(AllItems(), InventoryFilterMode.ManagedByWingetOrStore, false);

        Assert.Equal(
            new[] { "Proven.NoUpdate", "Proven.Update", "Unproven.Update", "Store.App" },
            result.Items.Select(item => item.Id));
        Assert.Equal(6, result.Total);
        Assert.Equal(2, result.Hidden);
    }

    // ---------------------------------------------------------------- updates toggle

    [Fact]
    public void Apply_UpdatesToggleOn_InstalledMode_KeepsOnlyProvenItemsWithAnUpdate()
    {
        InventoryFilterResult result = InventoryFilter.Apply(AllItems(), InventoryFilterMode.InstalledByWingetOrStore, true);

        SoftwareItem single = Assert.Single(result.Items);
        Assert.Equal("Proven.Update", single.Id);
        Assert.Equal(6, result.Total);
        Assert.Equal(5, result.Hidden);
    }

    [Fact]
    public void Apply_UpdatesToggleOn_ManagedMode_KeepsOnlyWingetStoreItemsWithAnUpdate()
    {
        InventoryFilterResult result = InventoryFilter.Apply(AllItems(), InventoryFilterMode.ManagedByWingetOrStore, true);

        Assert.Equal(new[] { "Proven.Update", "Unproven.Update" }, result.Items.Select(item => item.Id));
        Assert.Equal(4, result.Hidden);
    }

    [Fact]
    public void Apply_WhenNothingPassesTheFilter_ReportsEveryItemHidden()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Other.App", source: "contoso")];

        InventoryFilterResult result = InventoryFilter.Apply(items, InventoryFilterMode.ManagedByWingetOrStore, false);

        Assert.Empty(result.Items);
        Assert.Equal(1, result.Total);
        Assert.Equal(1, result.Hidden);
    }

    [Fact]
    public void Apply_EmptySnapshot_ReportsEmptyWithZeroHidden()
    {
        InventoryFilterResult result = InventoryFilter.Apply([], InventoryFilterMode.InstalledByWingetOrStore, true);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.Total);
        Assert.Equal(0, result.Hidden);
    }

    // ---------------------------------------------------------------- labels

    [Fact]
    public void Summary_StatesModeAndUpdatesToggle()
    {
        var defaults = new InventoryViewOptions();

        Assert.Equal("Instalado por WinGet/Loja Microsoft · actualizações: não", InventoryFilter.Summary(defaults));

        defaults.Mode = InventoryFilterMode.ManagedByWingetOrStore;
        defaults.HasAvailableUpdatesOnly = true;

        Assert.Equal("Gerido por WinGet/Loja Microsoft · actualizações: sim", InventoryFilter.Summary(defaults));
    }

    [Fact]
    public void CaptionNote_StatesModeAndUpdatesToggle()
    {
        var options = new InventoryViewOptions();

        Assert.Equal(
            "filtro: Instalado por WinGet/Loja Microsoft · actualizações: não",
            InventoryFilter.CaptionNote(options));

        options.Mode = InventoryFilterMode.ManagedByWingetOrStore;
        options.HasAvailableUpdatesOnly = true;

        Assert.Equal(
            "filtro: Gerido por WinGet/Loja Microsoft · actualizações: sim",
            InventoryFilter.CaptionNote(options));
    }
}
