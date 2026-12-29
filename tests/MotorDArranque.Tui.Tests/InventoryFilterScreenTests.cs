using MotorDArranque.Tui.Menus;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

public class InventoryFilterScreenTests
{
    private static TestConsole CreateConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        console.Profile.Capabilities.Interactive = true;
        return console;
    }

    [Fact]
    public void Prompt_DefaultState_RendersRadioAndCheckboxGlyphs_AndEscapeReturnsBack()
    {
        TestConsole console = CreateConsole();
        var options = new InventoryViewOptions();
        SelectionPrompt<InventoryFilterScreen.FilterChoice> prompt = InventoryFilterScreen.CreatePrompt(options);
        console.Input.PushKey(ConsoleKey.Escape);

        InventoryFilterScreen.FilterChoice choice = console.Prompt(prompt);

        Assert.Equal(InventoryFilterScreen.FilterChoice.Back, choice);
        string output = console.Output;
        // Radio: installed is selected, managed is not.
        Assert.Contains("◉ Instalado por WinGet/Loja Microsoft", output);
        Assert.Contains("○ Gerido por WinGet/Loja Microsoft", output);
        // Checkbox: updates toggle is off by default.
        Assert.Contains("[ ] Só com actualizações disponíveis", output);
        Assert.Contains("Voltar", output);
    }

    [Fact]
    public void Prompt_WithManagedModeAndUpdatesOn_RendersTheSwappedGlyphs()
    {
        TestConsole console = CreateConsole();
        var options = new InventoryViewOptions
        {
            Mode = InventoryFilterMode.ManagedByWingetOrStore,
            HasAvailableUpdatesOnly = true,
        };
        SelectionPrompt<InventoryFilterScreen.FilterChoice> prompt = InventoryFilterScreen.CreatePrompt(options);
        console.Input.PushKey(ConsoleKey.Escape);

        console.Prompt(prompt);

        string output = console.Output;
        Assert.Contains("○ Instalado por WinGet/Loja Microsoft", output);
        Assert.Contains("◉ Gerido por WinGet/Loja Microsoft", output);
        Assert.Contains("[x] Só com actualizações disponíveis", output);
        // Never both radio glyphs on the same option.
        Assert.DoesNotContain("◉ Instalado por", output);
    }

    [Fact]
    public void ApplyChoice_ModeChoicesAreMutuallyExclusiveRadioButtons()
    {
        var options = new InventoryViewOptions();

        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.ManagedByWingetOrStore);
        Assert.Equal(InventoryFilterMode.ManagedByWingetOrStore, options.Mode);
        Assert.False(options.HasAvailableUpdatesOnly);

        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.InstalledByWingetOrStore);
        Assert.Equal(InventoryFilterMode.InstalledByWingetOrStore, options.Mode);
    }

    [Fact]
    public void ApplyChoice_UpdatesChoiceFlipsTheCheckbox_AndBackChangesNothing()
    {
        var options = new InventoryViewOptions();

        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.UpdatesToggle);
        Assert.True(options.HasAvailableUpdatesOnly);

        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.UpdatesToggle);
        Assert.False(options.HasAvailableUpdatesOnly);

        options.Mode = InventoryFilterMode.ManagedByWingetOrStore;
        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.UpdatesToggle);
        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.Back);

        Assert.Equal(InventoryFilterMode.ManagedByWingetOrStore, options.Mode);
        Assert.True(options.HasAvailableUpdatesOnly);
    }

    [Fact]
    public void Label_ReflectsTheCurrentStateImmediately()
    {
        var options = new InventoryViewOptions();

        Assert.Equal(
            "[green]◉[/] Instalado por WinGet/Loja Microsoft",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.InstalledByWingetOrStore, options));
        Assert.Equal(
            "○ Gerido por WinGet/Loja Microsoft",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.ManagedByWingetOrStore, options));
        Assert.Equal(
            "[[ ]] Só com actualizações disponíveis",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.UpdatesToggle, options));

        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.ManagedByWingetOrStore);
        InventoryFilterScreen.ApplyChoice(options, InventoryFilterScreen.FilterChoice.UpdatesToggle);

        Assert.Equal(
            "○ Instalado por WinGet/Loja Microsoft",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.InstalledByWingetOrStore, options));
        Assert.Equal(
            "[green]◉[/] Gerido por WinGet/Loja Microsoft",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.ManagedByWingetOrStore, options));
        Assert.Equal(
            "[green][[x]][/] Só com actualizações disponíveis",
            InventoryFilterScreen.Label(InventoryFilterScreen.FilterChoice.UpdatesToggle, options));
    }

    [Fact]
    public void MainMenuFiltersLabel_SummarizesTheActiveFilterState()
    {
        var options = new InventoryViewOptions();

        string defaultLabel = MainMenu.FiltersLabel(options);
        Assert.Contains("Filtros:", defaultLabel);
        Assert.Contains("Instalado por WinGet/Loja Microsoft", defaultLabel);
        Assert.Contains("actualizações: não", defaultLabel);

        options.Mode = InventoryFilterMode.ManagedByWingetOrStore;
        options.HasAvailableUpdatesOnly = true;

        string changed = MainMenu.FiltersLabel(options);
        Assert.Contains("Gerido por WinGet/Loja Microsoft", changed);
        Assert.Contains("actualizações: sim", changed);
    }
}
