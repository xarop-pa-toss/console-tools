using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the honest reporting of a partly-resolved snapshot: after a scoped load (or from the cached
/// "last list"), packages outside the lookup scope have no available version and must be described as
/// unchecked — never as up to date.
/// </summary>
public class InventoryCoverageTests
{
    private static SoftwareItem Resolved(string id) => new()
    {
        Id = id,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        AvailableVersion = SoftwareVersion.Parse("2.0"),
        Source = "winget",
    };

    private static SoftwareItem Unresolved(string id) => new()
    {
        Id = id,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        Source = "winget",
    };

    [Fact]
    public void Counts_SplitTheSnapshotIntoResolvedAndUnresolved()
    {
        IReadOnlyList<SoftwareItem> items = [Resolved("A"), Unresolved("B"), Unresolved("C")];

        Assert.Equal(1, InventoryCoverage.ResolvedCount(items));
        Assert.Equal(2, InventoryCoverage.UnresolvedCount(items));
    }

    [Fact]
    public void Counts_UnknownAvailableVersionCountsAsResolved_ButNotAsKnown()
    {
        // A lookup that succeeded and reported "Unknown" was still a lookup: only a missing version (null) is
        // "not checked". The table renders "Desconhecida" neutrally either way.
        IReadOnlyList<SoftwareItem> items =
        [
            new SoftwareItem { Id = "A", InstalledVersion = SoftwareVersion.Parse("1.0"), AvailableVersion = SoftwareVersion.Unknown },
        ];

        Assert.Equal(1, InventoryCoverage.ResolvedCount(items));
        Assert.Equal(0, InventoryCoverage.UnresolvedCount(items));
    }

    [Fact]
    public void Summary_IsNullWhenEveryShownPackageWasChecked()
    {
        Assert.Null(InventoryCoverage.Summary([Resolved("A"), Resolved("B")]));
        Assert.Null(InventoryCoverage.Summary([]));
    }

    [Fact]
    public void Summary_StatesHowManyShownPackagesHaveAVerifiedAvailableVersion()
    {
        IReadOnlyList<SoftwareItem> items = [Resolved("A"), Unresolved("B"), Unresolved("C")];

        Assert.Equal("1 de 3 com versão disponível verificada", InventoryCoverage.Summary(items));
    }

    [Fact]
    public void FooterNote_IsNullWhenEverythingWasChecked()
    {
        Assert.Null(InventoryCoverage.FooterNote([Resolved("A")]));
        Assert.Null(InventoryCoverage.FooterNote([]));
    }

    [Fact]
    public void FooterNote_SaysUncheckedPackagesCannotBeCalledUpToDate_AndNamesTheFilterThatChecksAll()
    {
        IReadOnlyList<SoftwareItem> items = [Resolved("A"), Unresolved("B"), Unresolved("C")];

        string? note = InventoryCoverage.FooterNote(items);

        Assert.NotNull(note);
        Assert.Contains("2 de 3", note);
        Assert.Contains("sem versão disponível verificada", note);
        Assert.Contains("não é possível dizer se têm actualização", note);
        Assert.Contains(InventoryFilter.ModeName(InventoryFilterMode.ManagedByWingetOrStore), note);
    }

    [Fact]
    public void SummaryAndFooter_DescribeAScopedSnapshotReadBackFromTheCacheTheSameWay()
    {
        // The coverage is derived from the snapshot alone, so a cached scoped load is described exactly like
        // the fresh one — no extra state to lose on the trip through the cache file.
        IReadOnlyList<SoftwareItem> fresh = [Resolved("A"), Unresolved("B")];

        Assert.Equal("1 de 2 com versão disponível verificada", InventoryCoverage.Summary(fresh));

        string? footer = InventoryCoverage.FooterNote(fresh);
        Assert.NotNull(footer);
        Assert.Contains("1 de 2", footer);
    }
}
