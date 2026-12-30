using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Tests.TestSupport;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the fuzzy search wiring in the inventory flow: the "Pesquisar na lista…" action narrows the
/// rendered table (with an active-query indicator and N de M match count) and clearing restores it; the
/// Actualizar / Desinstalar checklists ask for a query before the multi-select, empty query shows all
/// candidates, Actualizar still excludes packages with no available update, Desinstalar keeps the full
/// filtered list, Ctrl+C returns to the list and a query with no match says so without leaving the list.
/// </summary>
[Collection("AnsiConsole")]
public class InventorySearchTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static SoftwareItem Item(
        string id,
        string name,
        bool hasUpdate = false,
        bool installedByWingetOrStore = true,
        string source = "winget") => new()
    {
        Id = id,
        Name = name,
        Source = source,
        InstalledByWingetOrStore = installedByWingetOrStore,
        InstalledVersion = SoftwareVersion.Parse("1.0"),
        AvailableVersion = SoftwareVersion.Parse(hasUpdate ? "2.0" : "1.0"),
    };

    private static SoftwareState State(params SoftwareItem[] items) => new()
    {
        ToolId = "fake",
        CapturedAt = new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero),
        Items = items,
    };

    private static SoftwareState ThreeItemState() => State(
        Item("Git.Git", "Git", hasUpdate: true),
        Item("7zip.7zip", "7-Zip", hasUpdate: true),
        Item("Notepad++.Notepad++", "Notepad++"));

    private static SoftwareState ChecklistState() => State(
        Item("Git.Git", "Git", hasUpdate: true),
        Item("GitHub.Desktop", "GitHub Desktop", hasUpdate: true),
        Item("7zip.7zip", "7-Zip", hasUpdate: true),
        Item("Notepad++.Notepad++", "Notepad++"));

    private static InventoryScreen CreateScreen(
        TempDirectory temp,
        SoftwareState state,
        OperationCanceller? canceller = null)
    {
        var options = new InventoryViewOptions();
        var cache = new InventoryCache(Path.Combine(temp.Path, "inventory.json"), NullLogger<InventoryCache>.Instance);
        cache.Save(state);
        var tool = new FakeSoftwareTool();
        canceller ??= TestCanceller.Quiet();

        return new InventoryScreen(
            new InventoryLoader(tool, NullLogger<InventoryLoader>.Instance, options, canceller),
            cache,
            options,
            new PackageOperations(tool, canceller, NullLogger<PackageOperations>.Instance),
            canceller,
            NullLogger<InventoryScreen>.Instance);
    }

    private static string Between(string output, string startMarker, string endMarker)
    {
        int start = output.LastIndexOf(startMarker, StringComparison.Ordinal);
        Assert.True(start >= 0, $"output does not contain '{startMarker}'");
        int end = output.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);
        return end < 0 ? output[start..] : output[start..end];
    }

    // ---------------------------------------------------------------- table search

    [Fact]
    public async Task RunAsync_SearchAction_NarrowsTheTable_AndShowsTheActiveQueryAndMatchCount()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ThreeItemState());

        console.Input.PushKey(ConsoleKey.DownArrow); // Actualizar -> Desinstalar
        console.Input.PushKey(ConsoleKey.DownArrow); // Desinstalar -> Pesquisar na lista
        console.Input.PushKey(ConsoleKey.Enter);     // choose Pesquisar na lista
        console.Input.PushTextWithEnter("git");       // query
        console.Input.PushKey(ConsoleKey.Escape);     // action prompt: Esc returns to the main menu

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        string output = console.Output;
        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Contains("Pesquisar na lista…", output);
        Assert.Contains("Programas instalados (3)", output);
        Assert.Contains("Pesquisa activa: 'git' — 1 de 3 pacote(s) correspondem.", output);
        Assert.Contains("Programas instalados (1)", output);
    }

    [Fact]
    public async Task RunAsync_ClearSearchEntry_RestoresTheWholeFilteredList()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ThreeItemState());

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("git");       // search active
        console.Input.PushKey(ConsoleKey.DownArrow); // Actualizar -> Desinstalar
        console.Input.PushKey(ConsoleKey.DownArrow); // Desinstalar -> Pesquisar
        console.Input.PushKey(ConsoleKey.DownArrow); // Pesquisar -> Limpar pesquisa
        console.Input.PushKey(ConsoleKey.Enter);     // clear
        console.Input.PushKey(ConsoleKey.Escape);    // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        string output = console.Output;
        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Contains("Limpar pesquisa", output);
        int searchLine = output.LastIndexOf("Pesquisa activa: 'git' — 1 de 3", StringComparison.Ordinal);
        int restoredLine = output.LastIndexOf("Programas instalados (3)", StringComparison.Ordinal);
        Assert.True(searchLine >= 0, "the active search indicator was never rendered");
        Assert.True(restoredLine > searchLine, "clearing the search must render the full list again");
    }

    [Fact]
    public async Task RunAsync_EmptySearchQuery_ClearsTheSearch()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ThreeItemState());

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("git");       // first search
        console.Input.PushKey(ConsoleKey.DownArrow); // -> Desinstalar
        console.Input.PushKey(ConsoleKey.DownArrow); // -> Pesquisar
        console.Input.PushKey(ConsoleKey.Enter);     // choose Pesquisar again
        console.Input.PushKey(ConsoleKey.Enter);     // empty answer clears the search
        console.Input.PushKey(ConsoleKey.Escape);    // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        string output = console.Output;
        Assert.True(result.Succeeded);
        int searchLine = output.LastIndexOf("Pesquisa activa: 'git' — 1 de 3", StringComparison.Ordinal);
        int restoredLine = output.LastIndexOf("Programas instalados (3)", StringComparison.Ordinal);
        Assert.True(searchLine >= 0, "the active search indicator was never rendered");
        Assert.True(restoredLine > searchLine, "an empty query must clear the search and show the full list");
    }

    [Fact]
    public async Task RunAsync_SearchWithNoMatch_ShowsTheNoMatchMessage_AndStaysInTheList()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ThreeItemState());

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("zzz");
        console.Input.PushKey(ConsoleKey.Escape); // action prompt: back to main menu

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        string output = console.Output;
        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Null(result.Information);
        Assert.Contains("Pesquisa activa: 'zzz' — 0 de 3 pacote(s) correspondem.", output);
        Assert.Contains("Nenhum pacote corresponde à pesquisa 'zzz' (0 de 3 pacote(s)).", output);
        Assert.Contains("Programas instalados (0)", output);
    }

    [Fact]
    public async Task RunAsync_Search_ComposesWithTheViewFilter()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        SoftwareState state = State(
            Item("Proven.Git", "Git", hasUpdate: true, installedByWingetOrStore: true),
            Item("Unproven.Git", "Git Unofficial", hasUpdate: true, installedByWingetOrStore: false));
        InventoryScreen screen = CreateScreen(temp, state);

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("git");
        console.Input.PushKey(ConsoleKey.Escape);

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        string output = console.Output;
        Assert.True(result.Succeeded);
        // The default view (installed by WinGet/Store) already hides the unproven package: the search runs
        // on top of it and reports 1 of 1 filtered package, never resurrecting the hidden one.
        Assert.Contains("Pesquisa activa: 'git' — 1 de 1 pacote(s) correspondem.", output);
    }

    [Fact]
    public async Task RunAsync_SearchQueryWithBrackets_RendersLiterallyInTheIndicator()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        SoftwareState state = State(Item("Evil.[red]Pkg", "Evil[red]Name", hasUpdate: true));
        InventoryScreen screen = CreateScreen(temp, state);

        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.DownArrow);
        console.Input.PushKey(ConsoleKey.Enter);
        console.Input.PushTextWithEnter("evil[red]");
        console.Input.PushKey(ConsoleKey.Escape);

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        // Brackets in the query are operator input: the rendering must show them literally, never parse
        // them as Spectre markup (the caption renders as markup too, so it had to be escaped as well).
        Assert.Contains("Pesquisa activa: 'evil[red]' — 1 de 1 pacote(s) correspondem.", console.Output);
    }

    // ---------------------------------------------------------------- checklist search

    [Fact]
    public async Task RunAsync_ActualizarChecklistSearch_NarrowsTheChecklistToMatchesOnly()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ChecklistState());

        console.Input.PushKey(ConsoleKey.Enter);  // action prompt: Actualizar (default)
        console.Input.PushTextWithEnter("git");   // checklist search
        console.Input.PushKey(ConsoleKey.Escape); // selection prompt: back to the list
        console.Input.PushKey(ConsoleKey.Escape); // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        string checklist = Between(console.Output, "Seleccione os pacotes a actualizar", "Programas instalados (");
        Assert.Contains("Seleccione os pacotes a actualizar (2)", checklist);
        Assert.Contains("Git", checklist);
        Assert.Contains("GitHub Desktop", checklist);
        Assert.DoesNotContain("7-Zip", checklist);
        Assert.DoesNotContain("Notepad++", checklist);
    }

    [Fact]
    public async Task RunAsync_ActualizarChecklistEmptyQuery_ShowsAllUpdatableCandidates_NotNonUpdatableOnes()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ChecklistState());

        console.Input.PushKey(ConsoleKey.Enter);  // action prompt: Actualizar
        console.Input.PushKey(ConsoleKey.Enter);  // checklist search: empty = every candidate
        console.Input.PushKey(ConsoleKey.Escape); // selection prompt: back to the list
        console.Input.PushKey(ConsoleKey.Escape); // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        string checklist = Between(console.Output, "Seleccione os pacotes a actualizar", "Programas instalados (");
        Assert.Contains("Seleccione os pacotes a actualizar (3)", checklist);
        Assert.Contains("Git", checklist);
        Assert.Contains("GitHub Desktop", checklist);
        Assert.Contains("7-Zip", checklist);
        // Notepad++ has no available update: the Actualizar rule still excludes it.
        Assert.DoesNotContain("Notepad++", checklist);
    }

    [Fact]
    public async Task RunAsync_ActualizarChecklistSearch_NeverOffersNonUpdatablePackages()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        SoftwareState state = State(
            Item("Git.Git", "Git", hasUpdate: true),
            Item("7zip.7zip", "7-Zip"));
        InventoryScreen screen = CreateScreen(temp, state);

        console.Input.PushKey(ConsoleKey.Enter);  // Actualizar
        console.Input.PushTextWithEnter("zip");   // matches only the non-updatable 7-Zip candidate set
        console.Input.PushKey(ConsoleKey.Escape); // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        Assert.DoesNotContain("Seleccione os pacotes", console.Output);
        Assert.Contains("Nenhum pacote corresponde a 'zip' nesta lista.", console.Output);
    }

    [Fact]
    public async Task RunAsync_DesinstalarChecklistSearch_UsesTheFullFilteredList_NotTheUpdatesRule()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        SoftwareState state = State(
            Item("Git.Git", "Git", hasUpdate: true),
            Item("7zip.7zip", "7-Zip"),
            Item("Notepad++.Notepad++", "Notepad++"));
        InventoryScreen screen = CreateScreen(temp, state);

        console.Input.PushKey(ConsoleKey.DownArrow); // Desinstalar
        console.Input.PushKey(ConsoleKey.Enter);     // choose Desinstalar
        console.Input.PushTextWithEnter("zip");      // checklist search
        console.Input.PushKey(ConsoleKey.Escape);    // selection prompt: back to the list
        console.Input.PushKey(ConsoleKey.Escape);    // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        string checklist = Between(console.Output, "Seleccione os pacotes a desinstalar", "Programas instalados (");
        Assert.Contains("Seleccione os pacotes a desinstalar (1)", checklist);
        Assert.Contains("7-Zip", checklist);
        Assert.DoesNotContain("Git", checklist);
        Assert.DoesNotContain("Notepad++", checklist);
    }

    [Fact]
    public async Task RunAsync_ChecklistSearchWithNoMatch_SaysSoAndReturnsToTheList()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        TestConsole console = host.Console;
        InventoryScreen screen = CreateScreen(temp, ThreeItemState());

        console.Input.PushKey(ConsoleKey.Enter); // Actualizar
        console.Input.PushTextWithEnter("zzz");  // checklist search matches nothing
        console.Input.PushKey(ConsoleKey.Escape); // action prompt: back

        UiResult result = await screen.RunAsync(InventoryLoadSource.Cache);

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.DoesNotContain("Seleccione os pacotes", console.Output);
        Assert.Contains("Nenhum pacote corresponde a 'zzz' nesta lista.", console.Output);
    }

    // ---------------------------------------------------------------- Ctrl+C returns to the list

    [Fact]
    public async Task RunAsync_CtrlCAtSearchPrompt_ReturnsToTheListWithTheSearchUnchanged()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        var input = new CancellableTestInput();
        AnsiConsole.Console = new TestInputConsole(host.Console, input);
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.With(interrupts, new RecordingInputInjector());
        using IDisposable subscription = canceller.AttachToConsole();
        InventoryScreen screen = CreateScreen(temp, ThreeItemState(), canceller);

        input.PushKey(ConsoleKey.DownArrow);
        input.PushKey(ConsoleKey.DownArrow);
        input.PushKey(ConsoleKey.Enter); // choose Pesquisar na lista
        Task<UiResult> run = screen.RunAsync(InventoryLoadSource.Cache);
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise(); // Ctrl+C at the search prompt: back to the list, search unchanged
        input.PushKey(ConsoleKey.Escape); // action prompt: back to the main menu

        UiResult result = await run.WaitAsync(Timeout);

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.DoesNotContain("Pesquisa activa:", host.Console.Output);
    }

    [Fact]
    public async Task RunAsync_CtrlCAtChecklistSearchPrompt_ReturnsToTheList()
    {
        using var host = new TestConsoleHost();
        using var temp = new TempDirectory();
        var input = new CancellableTestInput();
        AnsiConsole.Console = new TestInputConsole(host.Console, input);
        var interrupts = new ManualInterruptSource();
        OperationCanceller canceller = TestCanceller.With(interrupts, new RecordingInputInjector());
        using IDisposable subscription = canceller.AttachToConsole();
        InventoryScreen screen = CreateScreen(temp, ThreeItemState(), canceller);

        input.PushKey(ConsoleKey.Enter); // choose Actualizar (default)
        Task<UiResult> run = screen.RunAsync(InventoryLoadSource.Cache);
        await input.Waiting.WaitAsync(Timeout);
        interrupts.Raise(); // Ctrl+C at the checklist search prompt: back to the list
        input.PushKey(ConsoleKey.Escape); // action prompt: back to the main menu

        UiResult result = await run.WaitAsync(Timeout);

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.DoesNotContain("Seleccione os pacotes", host.Console.Output);
    }

    // ---------------------------------------------------------------- prompt builders

    [Fact]
    public void ActionPrompt_WithoutASearch_OffersSearchButNoClearEntry_AndEscapeReturnsBack()
    {
        TestConsole console = CreatePromptConsole();
        console.Input.PushKey(ConsoleKey.Escape);

        InventoryScreen.InventoryAction action = console.Prompt(InventoryScreen.CreateActionPrompt());

        Assert.Equal(InventoryScreen.InventoryAction.Back, action);
        Assert.Contains("Pesquisar na lista…", console.Output);
        Assert.DoesNotContain("Limpar pesquisa", console.Output);
    }

    [Fact]
    public void ActionPrompt_WithAnActiveSearch_StatesTheQueryAndOffersClearSearch()
    {
        TestConsole console = CreatePromptConsole();
        console.Input.PushKey(ConsoleKey.Escape);

        InventoryScreen.InventoryAction action =
            console.Prompt(InventoryScreen.CreateActionPrompt("git"));

        Assert.Equal(InventoryScreen.InventoryAction.Back, action);
        Assert.Contains("Pesquisa activa: 'git'", console.Output);
        Assert.Contains("Pesquisar na lista…", console.Output);
        Assert.Contains("Limpar pesquisa", console.Output);
    }

    [Fact]
    public void SearchPrompt_NamesTheClearAndBackHints_AndEscapesAnActiveQuery()
    {
        TestConsole console = CreatePromptConsole();
        console.Input.PushKey(ConsoleKey.Enter);

        string answer = console.Prompt(InventoryScreen.CreateSearchPrompt("evil[red]query"));

        Assert.Equal(string.Empty, answer);
        Assert.Contains("vazio limpa a pesquisa", console.Output);
        Assert.Contains("Ctrl+C volta à lista", console.Output);
        Assert.Contains("evil[red]query", console.Output);
    }

    [Theory]
    [InlineData(SoftwareOperationKind.Upgrade, "Pesquisar pacotes a actualizar", "vazio mostra todos")]
    [InlineData(SoftwareOperationKind.Uninstall, "Pesquisar pacotes a desinstalar", "vazio mostra todos")]
    public void ChecklistSearchPrompt_IsKindSpecific_AndNamesTheHints(
        SoftwareOperationKind kind,
        string expectedTitle,
        string expectedHint)
    {
        TestConsole console = CreatePromptConsole();
        console.Input.PushKey(ConsoleKey.Enter);

        string answer = console.Prompt(InventoryScreen.CreateChecklistSearchPrompt(kind));

        Assert.Equal(string.Empty, answer);
        Assert.Contains(expectedTitle, console.Output);
        Assert.Contains(expectedHint, console.Output);
        Assert.Contains("Ctrl+C volta à lista", console.Output);
    }

    private static TestConsole CreatePromptConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        console.Profile.Capabilities.Interactive = true;
        return console;
    }
}
