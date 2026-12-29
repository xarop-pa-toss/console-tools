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
            InventoryScreen.CreateSelectionPrompt(SoftwareOperationKind.Upgrade, [Item("Git.Git"), Item("7zip.7zip")]);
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
            new SoftwareItem { Id = "Git.Git", Name = "Git", InstalledVersion = SoftwareVersion.Parse("2.47.1") },
        };
        MultiSelectionPrompt<SoftwareItem> prompt =
            InventoryScreen.CreateSelectionPrompt(SoftwareOperationKind.Upgrade, items);
        console.Input.PushKey(ConsoleKey.Escape);

        console.Prompt(prompt);

        Assert.Contains("Git", console.Output);
        Assert.DoesNotContain("Git.Git", console.Output);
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
