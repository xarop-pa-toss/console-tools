using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

public class PackageBuilderPromptTests
{
    private static TestConsole CreateConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        console.Profile.Capabilities.Interactive = true;
        return console;
    }

    [Fact]
    public void StepPrompt_ShowsThePickedCountAndEveryStep_AndEscapeCancels()
    {
        TestConsole console = CreateConsole();
        SelectionPrompt<PackageBuilderScreen.BuilderStep> prompt = PackageBuilderScreen.CreateStepPrompt(3);
        console.Input.PushKey(ConsoleKey.Escape);

        PackageBuilderScreen.BuilderStep step = console.Prompt(prompt);

        Assert.Equal(PackageBuilderScreen.BuilderStep.Cancel, step);
        string output = console.Output;
        Assert.Contains("Pacote em construção: 3 programa(s)", output);
        Assert.Contains("Adicionar dos programas instalados neste PC", output);
        Assert.Contains("Procurar no catálogo do WinGet", output);
        Assert.Contains("Guardar pacote (manifesto JSON)", output);
        Assert.Contains("Cancelar", output);
    }

    [Fact]
    public void InstalledSelectionPrompt_EscapeReturnsNoSelection()
    {
        TestConsole console = CreateConsole();
        var items = new[]
        {
            new SoftwareItem { Id = "Git.Git", InstalledVersion = SoftwareVersion.Parse("2.47.1"), Source = "winget" },
        };
        MultiSelectionPrompt<SoftwareItem> prompt = PackageBuilderScreen.CreateInstalledSelectionPrompt(items);
        console.Input.PushKey(ConsoleKey.Escape);

        List<SoftwareItem> selected = console.Prompt(prompt);

        Assert.Empty(selected);
        Assert.Contains("Git.Git", console.Output);
        Assert.Contains("Esc volta ao construtor", console.Output);
    }

    [Fact]
    public void SearchSelectionPrompt_RendersNamesAndEscapesMarkup_AndEscapeReturnsNoSelection()
    {
        TestConsole console = CreateConsole();
        var results = new[]
        {
            new SoftwareSearchResult
            {
                Id = "Evil.[red]Id",
                Name = "Evil[red]Name[/]",
                Version = SoftwareVersion.Parse("1.2.3"),
                Source = "winget",
            },
        };
        MultiSelectionPrompt<SoftwareSearchResult> prompt = PackageBuilderScreen.CreateSearchSelectionPrompt(results);
        console.Input.PushKey(ConsoleKey.Escape);

        List<SoftwareSearchResult> selected = console.Prompt(prompt);

        Assert.Empty(selected);
        Assert.Contains("Evil[red]Name[/]", console.Output);
        Assert.Contains("Evil.[red]Id", console.Output);
        Assert.Contains("1.2.3", console.Output);
    }
}
