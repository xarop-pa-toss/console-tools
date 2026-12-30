using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Tests.TestSupport;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the "Instalar programa" flow: catalog search → multi-select → deduplicated queue → install the
/// queue, and the cancellation paths (a cancelled search keeps the queue intact).
/// </summary>
[Collection("AnsiConsole")]
public class InstallScreenTests
{
    private static TestConsole CreateConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 200;
        console.Profile.Capabilities.Interactive = true;
        return console;
    }

    private static SoftwareSearchResult Found(string id, string name, string version = "1.0", string source = "winget")
        => new() { Id = id, Name = name, Version = SoftwareVersion.Parse(version), Source = source };

    private static OperationResult<SoftwareOperationResult> InstallSucceeded(SoftwarePackageRequest request)
        => OperationResult<SoftwareOperationResult>.Success(new SoftwareOperationResult
        {
            PackageId = request.Id,
            Operation = SoftwareOperationKind.Install,
            ExitCode = 0,
        });

    // ---------------------------------------------------------------- prompt builders

    [Fact]
    public void StepPrompt_ShowsTheQueuedCountAndEveryStep_AndEscapeCancels()
    {
        TestConsole console = CreateConsole();
        console.Input.PushKey(ConsoleKey.Escape);

        InstallScreen.InstallStep step = console.Prompt(InstallScreen.CreateStepPrompt(2));

        Assert.Equal(InstallScreen.InstallStep.Cancel, step);
        string output = console.Output;
        Assert.Contains("Lista de instalação: 2 programa(s)", output);
        Assert.Contains("Procurar e adicionar programa", output);
        Assert.Contains("Instalar a lista (2 programa(s))", output);
        Assert.Contains("Remover programa da lista", output);
        Assert.Contains("Cancelar", output);
    }

    [Fact]
    public void SearchSelectionPrompt_RendersNameIdVersionAndSource_AndEscapesMarkup()
    {
        TestConsole console = CreateConsole();
        SoftwareSearchResult[] results =
        [
            new()
            {
                Id = "Evil.[red]Id",
                Name = "Evil[red]Name[/]",
                Version = SoftwareVersion.Parse("1.2.3"),
                Source = "winget",
            },
        ];
        console.Input.PushKey(ConsoleKey.Escape);

        List<SoftwareSearchResult> selected = console.Prompt(InstallScreen.CreateSearchSelectionPrompt(results));

        Assert.Empty(selected);
        string output = console.Output;
        Assert.Contains("Evil[red]Name[/]", output);
        Assert.Contains("Evil.[red]Id", output);
        Assert.Contains("1.2.3", output);
        Assert.Contains("winget", output);
        Assert.Contains("Esc volta à lista", output);
    }

    [Fact]
    public void RemovePrompt_ShowsTheQueuedIds_AndEscapeReturnsMinusOne()
    {
        TestConsole console = CreateConsole();
        PackageRequirement[] packages =
        [
            new() { Id = "Git.Git", Source = "winget" },
            new() { Id = "7zip.7zip" },
        ];
        console.Input.PushKey(ConsoleKey.Escape);

        int index = console.Prompt(InstallScreen.CreateRemovePrompt(packages));

        Assert.Equal(-1, index);
        Assert.Contains("Git.Git", console.Output);
        Assert.Contains("7zip.7zip", console.Output);
        Assert.Contains("última", console.Output);
    }

    // ---------------------------------------------------------------- flow

    [Fact]
    public async Task RunAsync_SearchesPicksAndInstallsTheQueuedList()
    {
        using var host = new TestConsoleHost();
        var installed = new List<SoftwarePackageRequest>();
        var tool = new FakeSoftwareTool
        {
            SearchHandler = (query, _, _, _) =>
            {
                Assert.Equal("git", query);
                return Task.FromResult(OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success(
                [
                    Found("Git.Git", "Git", "2.48.0"),
                    Found("7zip.7zip", "7-Zip", "24.09"),
                ]));
            },
            InstallHandler = (request, _, _) =>
            {
                installed.Add(request);
                return Task.FromResult(InstallSucceeded(request));
            },
        };
        InstallScreen screen = CreateScreen(tool);
        TestConsole console = host.Console;

        console.Input.PushTextWithEnter("git");   // search query
        console.Input.PushKey(ConsoleKey.Spacebar); // select Git.Git
        console.Input.PushKey(ConsoleKey.Enter);    // confirm the selection
        console.Input.PushKey(ConsoleKey.DownArrow); // queue menu: Search -> Install
        console.Input.PushKey(ConsoleKey.Enter);    // choose Install
        console.Input.PushKey(ConsoleKey.Enter);    // accept the install confirm (default yes)

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        SoftwarePackageRequest request = Assert.Single(installed);
        Assert.Equal("Git.Git", request.Id);
        // The advertised search version is informational: the queue asks Core for the latest version.
        Assert.Null(request.Version);
        Assert.Equal("winget", request.Source);

        ItemOutcome outcome = Assert.Single(result.ItemOutcomes);
        Assert.Equal("Git.Git", outcome.Id);
        Assert.True(outcome.Succeeded);
        Assert.Contains("q / Ctrl+C cancela", console.Output);
        Assert.Contains("Programas a instalar (1)", console.Output);
    }

    [Fact]
    public async Task RunAsync_CancelledSearch_KeepsTheQueueAndReturnsToIt()
    {
        using var host = new TestConsoleHost();
        int searches = 0;
        var tool = new FakeSoftwareTool
        {
            SearchHandler = (_, _, _, _) =>
            {
                searches++;
                if (searches == 1)
                {
                    return Task.FromResult(OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success(
                    [
                        Found("Git.Git", "Git", "2.48.0"),
                    ]));
                }

                // The operator presses Ctrl+C / "q" while the second search runs: Core throws OCE.
                throw new OperationCanceledException();
            },
        };
        InstallScreen screen = CreateScreen(tool);
        TestConsole console = host.Console;

        console.Input.PushTextWithEnter("git");   // first search
        console.Input.PushKey(ConsoleKey.Spacebar); // select Git.Git
        console.Input.PushKey(ConsoleKey.Enter);    // confirm the selection -> queued
        console.Input.PushKey(ConsoleKey.Enter);    // queue menu: choose Search (first entry)
        console.Input.PushTextWithEnter("7zip");  // second search: cancelled
        console.Input.PushKey(ConsoleKey.Escape);   // leave the queue menu

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Empty(result.ItemOutcomes);
        Assert.Equal(2, searches);
        string output = console.Output;
        // A cancelled search returns silently: no cancellation notice is shown.
        Assert.DoesNotContain("cancelad", output, StringComparison.OrdinalIgnoreCase);
        // The queue kept the first pick and was shown again after the cancelled search.
        Assert.Contains("Programas a instalar (1)", output);
        Assert.Contains("Git.Git", output);
    }

    [Fact]
    public async Task RunAsync_BlankQueryWithNothingQueued_LeavesWithoutInstallPrompt()
    {
        using var host = new TestConsoleHost();
        var tool = new FakeSoftwareTool();
        InstallScreen screen = CreateScreen(tool);
        TestConsole console = host.Console;
        console.Input.PushKey(ConsoleKey.Enter); // empty search answer

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Null(result.Information);
        Assert.Empty(result.ItemOutcomes);
        string output = console.Output;
        Assert.Contains("Pesquisar programa no catálogo do WinGet", output);
        Assert.Contains("vazio para voltar", output);
        Assert.DoesNotContain("Instalar a lista", output);
    }

    [Fact]
    public async Task RunAsync_NoSearchResults_SaysSoAndDoesNotOpenAnEmptySelection()
    {
        using var host = new TestConsoleHost();
        var tool = new FakeSoftwareTool
        {
            SearchHandler = (_, _, _, _) => Task.FromResult(
                OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success([])),
        };
        InstallScreen screen = CreateScreen(tool);
        TestConsole console = host.Console;
        console.Input.PushTextWithEnter("zzz");
        console.Input.PushKey(ConsoleKey.Enter); // leave after the empty result message

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Contains("Sem resultados no catálogo para 'zzz'", console.Output);
    }

    [Fact]
    public async Task RunAsync_RemoveDropsThePickAndAllowsReaddingIt()
    {
        using var host = new TestConsoleHost();
        var tool = new FakeSoftwareTool
        {
            SearchHandler = (_, _, _, _) => Task.FromResult(OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success(
            [
                Found("Git.Git", "Git", "2.48.0"),
                Found("7zip.7zip", "7-Zip", "24.09"),
            ])),
        };
        InstallScreen screen = CreateScreen(tool);
        TestConsole console = host.Console;

        console.Input.PushTextWithEnter("tools");
        console.Input.PushKey(ConsoleKey.Spacebar); // select Git.Git
        console.Input.PushKey(ConsoleKey.DownArrow); // move to 7zip.7zip
        console.Input.PushKey(ConsoleKey.Spacebar); // select 7zip.7zip
        console.Input.PushKey(ConsoleKey.Enter);    // confirm selection -> 2 queued
        console.Input.PushKey(ConsoleKey.DownArrow); // queue menu: Search -> Install
        console.Input.PushKey(ConsoleKey.DownArrow); // Install -> Remove
        console.Input.PushKey(ConsoleKey.Enter);    // choose Remove
        console.Input.PushKey(ConsoleKey.DownArrow); // second queue entry (7zip.7zip)
        console.Input.PushKey(ConsoleKey.Enter);    // remove it
        console.Input.PushKey(ConsoleKey.Escape);   // leave the queue menu

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Contains("Removido da lista: 7zip.7zip", console.Output);
        Assert.Contains("Programas a instalar (1)", console.Output);
    }

    private static InstallScreen CreateScreen(FakeSoftwareTool tool)
        => new(
            tool,
            new PackageOperations(tool, TestCanceller.Quiet(), NullLogger<PackageOperations>.Instance),
            TestCanceller.Quiet(),
            NullLogger<InstallScreen>.Instance);
}
