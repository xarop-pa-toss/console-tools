using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

public class InventoryFilterTests
{
    private static SoftwareItem Item(string id, string source) => new()
    {
        Id = id,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        Source = source,
    };

    [Fact]
    public void ViewOptions_DefaultToOnlyWingetAndStore()
    {
        var options = new InventoryViewOptions();

        Assert.True(options.OnlyWingetAndStore);
    }

    [Fact]
    public void Apply_WithFilterOff_ReturnsEveryItemUnchanged()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Git.Git", "winget"), Item("Other.App", "contoso")];

        IReadOnlyList<SoftwareItem> result = InventoryFilter.Apply(items, onlyWingetAndStore: false);

        Assert.Same(items, result);
    }

    [Fact]
    public void Apply_WithFilterOn_KeepsOnlyWingetAndStoreSources()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Git.Git", "winget"),
            Item("Store.App", "msstore"),
            Item("Other.App", "contoso"),
            Item("Unknown.Source", string.Empty),
            Item("Padded.App", "  WINGET  "),
        ];

        IReadOnlyList<SoftwareItem> result = InventoryFilter.Apply(items, onlyWingetAndStore: true);

        Assert.Equal(new[] { "Git.Git", "Store.App", "Padded.App" }, result.Select(item => item.Id));
    }

    [Fact]
    public void Apply_WithFilterOnAndNoMatchingItems_ReturnsEmptyList()
    {
        IReadOnlyList<SoftwareItem> items = [Item("Other.App", "contoso")];

        Assert.Empty(InventoryFilter.Apply(items, onlyWingetAndStore: true));
    }
}
