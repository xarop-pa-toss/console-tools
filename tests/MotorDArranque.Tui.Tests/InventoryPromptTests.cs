using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

public class InventoryPromptTests
{
    private static SoftwareItem Item(string id) => new()
    {
        Id = id,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        Source = "winget",
    };

    private static SoftwareItem UpdatableItem(string id, string name = "") => new()
    {
        Id = id,
        Name = name,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        AvailableVersion = SoftwareVersion.Parse("2.0"),
        Source = "winget",
    };

    private static TestConsole CreateConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        console.Profile.Capabilities.Interactive = true;
        return console;
    }

    [Fact]
    public void SelectionPrompt_ShowsTheBackHintOnThePrompt_AndEscapeReturnsNoSelection()
    {
        TestConsole console = CreateConsole();
        MultiSelectionPrompt<SoftwareItem> prompt =
            InventoryScreen.CreateSelectionPrompt(
                SoftwareOperationKind.Upgrade,
                [UpdatableItem("Git.Git"), UpdatableItem("7zip.7zip")]);
        console.Input.PushKey(ConsoleKey.Escape);

        List<SoftwareItem> selected = console.Prompt(prompt);

        Assert.Empty(selected);
        Assert.Contains("Esc volta à lista", console.Output);
        Assert.Contains("Git.Git", console.Output);
        Assert.Contains("7zip.7zip", console.Output);
    }

    [Fact]
    public void SelectionPrompt_IdentifiesEachPackageByItsName_NotItsId()
    {
        TestConsole console = CreateConsole();
        var items = new[]
        {
            new SoftwareItem
            {
                Id = "Git.Git",
                Name = "Git",
                InstalledVersion = SoftwareVersion.Parse("2.47.1"),
                AvailableVersion = SoftwareVersion.Parse("2.48.0"),
            },
        };
        MultiSelectionPrompt<SoftwareItem> prompt =
            InventoryScreen.CreateSelectionPrompt(SoftwareOperationKind.Upgrade, items);
        console.Input.PushKey(ConsoleKey.Escape);

        console.Prompt(prompt);

        Assert.Contains("Git", console.Output);
        Assert.DoesNotContain("Git.Git", console.Output);
    }

    // ---------------------------------------------------------------- Actualizar offers only updatable packages

    [Fact]
    public void SelectionCandidates_Upgrade_KeepsOnlyPackagesWithAnAvailableUpdate()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            UpdatableItem("Git.Git"),
            Item("7zip.7zip"),
            Item("Unresolved.Pkg"),
        ];

        IReadOnlyList<SoftwareItem> candidates =
            InventoryScreen.SelectionCandidates(items, SoftwareOperationKind.Upgrade);

        Assert.Equal("Git.Git", Assert.Single(candidates).Id);
    }

    [Fact]
    public void SelectionCandidates_Uninstall_KeepsEveryFilteredPackage()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            UpdatableItem("Git.Git"),
            Item("7zip.7zip"),
            Item("Unresolved.Pkg"),
        ];

        IReadOnlyList<SoftwareItem> candidates =
            InventoryScreen.SelectionCandidates(items, SoftwareOperationKind.Uninstall);

        Assert.Equal(new[] { "Git.Git", "7zip.7zip", "Unresolved.Pkg" }, candidates.Select(item => item.Id));
    }

    [Fact]
    public void SelectionCandidates_Upgrade_IsEmptyWhenNothingHasAnUpdate()
    {
        IReadOnlyList<SoftwareItem> items = [Item("7zip.7zip"), Item("Unresolved.Pkg")];

        Assert.Empty(InventoryScreen.SelectionCandidates(items, SoftwareOperationKind.Upgrade));
    }

    [Fact]
    public void UpgradeChecklist_NeverListsAPackageWithoutAnAvailableUpdate()
    {
        // The real prompt construction is the boundary: even if a caller hands it the whole filtered list, an
        // "Actualizar" checklist must not offer a package with nothing to upgrade.
        TestConsole console = CreateConsole();
        var items = new[]
        {
            UpdatableItem("Git.Git", "Git"),
            Item("7zip.7zip") with { Name = "7-Zip" },
        };

        MultiSelectionPrompt<SoftwareItem> prompt =
            InventoryScreen.CreateSelectionPrompt(SoftwareOperationKind.Upgrade, items);
        console.Input.PushKey(ConsoleKey.Escape);

        console.Prompt(prompt);

        Assert.Contains("Git", console.Output);
        Assert.DoesNotContain("7-Zip", console.Output);
    }

    [Fact]
    public void UninstallChecklist_KeepsPackagesWithoutAnAvailableUpdate()
    {
        TestConsole console = CreateConsole();
        var items = new[]
        {
            UpdatableItem("Git.Git", "Git"),
            Item("7zip.7zip") with { Name = "7-Zip" },
        };

        MultiSelectionPrompt<SoftwareItem> prompt =
            InventoryScreen.CreateSelectionPrompt(SoftwareOperationKind.Uninstall, items);
        console.Input.PushKey(ConsoleKey.Escape);

        console.Prompt(prompt);

        Assert.Contains("Git", console.Output);
        Assert.Contains("7-Zip", console.Output);
    }

    [Fact]
    public void UpgradeCandidates_AppliedAfterTheViewFilter_KeepOnlyVisibleUpdatablePackages()
    {
        // The flow filters the snapshot first (mode + updates toggle) and then narrows to updatable packages:
        // an unproven package with an update is not in the "installed by WinGet/Store" view, so it is not
        // offered for upgrade either.
        var options = new InventoryViewOptions { Mode = InventoryFilterMode.InstalledByWingetOrStore };
        var unprovenUpdate = new SoftwareItem
        {
            Id = "Unproven.Update",
            InstalledVersion = SoftwareVersion.Parse("1.0"),
            AvailableVersion = SoftwareVersion.Parse("2.0"),
            Source = "winget",
        };
        var provenUpdate = new SoftwareItem
        {
            Id = "Proven.Update",
            InstalledVersion = SoftwareVersion.Parse("1.0"),
            AvailableVersion = SoftwareVersion.Parse("2.0"),
            Source = "winget",
            InstalledByWingetOrStore = true,
        };

        IReadOnlyList<SoftwareItem> visible =
            InventoryFilter.Apply([unprovenUpdate, provenUpdate], options.Mode, options.HasAvailableUpdatesOnly).Items;

        IReadOnlyList<SoftwareItem> candidates =
            InventoryScreen.SelectionCandidates(visible, SoftwareOperationKind.Upgrade);

        Assert.Equal("Proven.Update", Assert.Single(candidates).Id);
    }

    [Fact]
    public void ActionPrompt_OffersTheMainMenuBackEntry_AndEscapeReturnsIt()
    {
        TestConsole console = CreateConsole();
        SelectionPrompt<InventoryScreen.InventoryAction> prompt = InventoryScreen.CreateActionPrompt();
        console.Input.PushKey(ConsoleKey.Escape);

        InventoryScreen.InventoryAction action = console.Prompt(prompt);

        Assert.Equal(InventoryScreen.InventoryAction.Back, action);
        Assert.Contains("Voltar ao menu principal", console.Output);
        Assert.Contains("Actualizar", console.Output);
        Assert.Contains("Desinstalar", console.Output);
    }

    [Fact]
    public void ActionPrompt_DefaultsToUpgradeWhenConfirmedWithoutNavigating()
    {
        TestConsole console = CreateConsole();
        SelectionPrompt<InventoryScreen.InventoryAction> prompt = InventoryScreen.CreateActionPrompt();
        console.Input.PushKey(ConsoleKey.Enter);

        InventoryScreen.InventoryAction action = console.Prompt(prompt);

        Assert.Equal(InventoryScreen.InventoryAction.Upgrade, action);
    }
}
