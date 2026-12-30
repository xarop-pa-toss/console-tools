using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Rendering;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// The main menu loop.
/// </summary>
/// <remarks>
/// <para>
/// Each iteration clears the screen, shows the menu, runs exactly one flow and hands that flow's single
/// <see cref="UiResult"/> to <see cref="MenuHandler"/>. Screens never call each other (no mutual recursion)
/// and never render their own outcome, so each result is handled exactly once.
/// </para>
/// <para>
/// Cancelling a flow is an operator action, not an exit and not a failure: an
/// <see cref="OperationCanceledException"/> escaping a flow (for example an inventory load cancelled with
/// Ctrl+C or "q") is mapped to an informational "Operação cancelada." result and the loop keeps running.
/// Only a cancelled app-level token (or "Sair") leaves the loop.
/// </para>
/// <para>
/// The menu entries are grouped: the inventory entry is unfolded into its full load, its cached "last list"
/// (only offered when <see cref="InventoryCache"/> has a usable snapshot) and the filters dialog
/// (<see cref="InventoryFilterScreen"/>: radio installed-by / managed-by WinGet-Loja plus the updates-only
/// toggle), whose label summarizes the active filter state. Spectre 0.57's
/// <see cref="SelectionPrompt{T}"/> has no non-selectable separator rows, but
/// <see cref="SelectionPromptExtensions.AddChoiceGroup{T}"/> adds an unselectable group header (skipped by
/// navigation in <see cref="SelectionMode.Leaf"/>) — rendering that header as a horizontal rule gives the
/// divider lines between groups without a selectable dead row.
/// </para>
/// <para>
/// Esc — and Ctrl+C, which cancels the active prompt like Esc — at the main menu resolves to
/// <see cref="MenuChoice.Stay"/>: the loop re-renders the main menu and never exits. Only the explicit
/// "Sair" entry (or a cancelled app-level token) leaves the loop.
/// </para>
/// </remarks>
public sealed class MainMenu(
    MenuHandler menuHandler,
    InventoryScreen inventoryScreen,
    InventoryFilterScreen filterScreen,
    InstallScreen installScreen,
    PackagesScreen packagesScreen,
    AboutScreen aboutScreen,
    InventoryCache inventoryCache,
    InventoryViewOptions viewOptions,
    OperationCanceller canceller,
    ILogger<MainMenu> logger)
{
    /// <summary>Notice shown when a flow is cancelled by the operator (Ctrl+C / "q" / Esc).</summary>
    internal const string CancelledNotice = "Operação cancelada.";

    internal enum MenuChoice
    {
        // Group headers: unselectable in the prompt, rendered as the divider line above their entries.
        InventoryGroup,
        ProgramsGroup,
        SystemGroup,

        LoadFull,
        LoadCached,
        Filters,
        Install,
        Packages,
        About,
        Exit,

        /// <summary>Cancel result of the menu prompt (Esc / Ctrl+C): stay on the main menu, never exit.</summary>
        Stay,
    }

    /// <summary>Runs the menu loop until the operator exits.</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AnsiConsole.Clear();
            ConsoleUtils.PrintLogo();

            MenuChoice choice = PromptChoice();
            while (choice == MenuChoice.Filters)
            {
                // The filters dialog edits the shared view options in place and re-prompts the menu (no
                // screen clear, so the operator sees the summary label change); nothing is loaded or cached
                // by the dialog itself.
                filterScreen.Run();
                choice = PromptChoice();
            }

            if (choice == MenuChoice.Stay)
            {
                // Esc / Ctrl+C at the main menu: stay (re-render the menu), never exit.
                logger.LogInformation("Main menu: cancel pressed; staying on the main menu.");
                continue;
            }

            if (choice == MenuChoice.Exit)
            {
                logger.LogInformation("Main menu: exit requested.");
                return;
            }

            logger.LogInformation("Main menu: {Choice} selected.", choice);

            UiResult result = await RunChoiceGuardedAsync(
                choice,
                () => RunChoiceAsync(choice, cancellationToken),
                chosen => Label(chosen, viewOptions, inventoryCache.GetState()),
                logger);

            menuHandler.Handle(result);
        }
    }

    /// <summary>
    /// Runs one choice and maps its failures to a <see cref="UiResult"/> so the menu loop survives them: a
    /// cancelled flow becomes the informational <see cref="CancelledNotice"/> (not a failure, not an exit)
    /// and an unexpected exception becomes a failed result naming the choice.
    /// </summary>
    internal static async Task<UiResult> RunChoiceGuardedAsync(
        MenuChoice choice,
        Func<Task<UiResult>> run,
        Func<MenuChoice, string> label,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            return await run();
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Main menu: choice {Choice} cancelled by the operator.", choice);
            return UiResult.Ok(CancelledNotice);
        }
        catch (Exception ex)
        {
            // One failing flow must not take the whole menu down; report it and keep the loop alive.
            logger.LogError(ex, "Main menu: choice {Choice} failed unexpectedly.", choice);
            return UiResult.Failure($"Erro inesperado em '{label(choice)}': {ex.Message}");
        }
    }

    private MenuChoice PromptChoice()
        => UiPrompt.Select(
            canceller,
            CreateChoicePrompt(viewOptions, inventoryCache.GetState()));

    /// <summary>
    /// Builds the main menu prompt. Esc (and Ctrl+C through the injected Esc) resolves to
    /// <see cref="MenuChoice.Stay"/>: the main menu is the root, so cancel means staying — never exiting.
    /// The cached "last list" entry is offered only when <paramref name="cached"/> is a usable snapshot.
    /// </summary>
    internal static SelectionPrompt<MenuChoice> CreateChoicePrompt(InventoryViewOptions options, SoftwareState? cached)
    {
        ArgumentNullException.ThrowIfNull(options);

        var prompt = new SelectionPrompt<MenuChoice>()
            .Title("[bold]Operações[/]\n[grey]Use ↑/↓ para escolher e Enter para confirmar.[/]")
            .PageSize(14)
            .WrapAround()
            .UseConverter(choice => Label(choice, options, cached))
            .HighlightStyle(Styles.Highlight)
            .AddCancelResult(MenuChoice.Stay);

        var inventoryChoices = new List<MenuChoice> { MenuChoice.LoadFull };
        if (cached is not null)
        {
            inventoryChoices.Add(MenuChoice.LoadCached);
        }

        inventoryChoices.Add(MenuChoice.Filters);

        prompt.AddChoiceGroup(MenuChoice.InventoryGroup, inventoryChoices);
        prompt.AddChoiceGroup(MenuChoice.ProgramsGroup, new[] { MenuChoice.Install, MenuChoice.Packages });
        prompt.AddChoiceGroup(MenuChoice.SystemGroup, new[] { MenuChoice.About, MenuChoice.Exit });

        return prompt;
    }

    private Task<UiResult> RunChoiceAsync(MenuChoice choice, CancellationToken cancellationToken) => choice switch
    {
        MenuChoice.LoadFull => inventoryScreen.RunAsync(InventoryLoadSource.Full, cancellationToken),
        MenuChoice.LoadCached => inventoryScreen.RunAsync(InventoryLoadSource.Cache, cancellationToken),
        MenuChoice.Install => installScreen.RunAsync(cancellationToken),
        MenuChoice.Packages => packagesScreen.RunAsync(cancellationToken),
        MenuChoice.About => aboutScreen.RunAsync(cancellationToken),
        _ => Task.FromResult(UiResult.Nothing()),
    };

    /// <summary>Label of one menu entry; <see cref="MenuChoice.Stay"/> is never rendered (cancel result only).</summary>
    internal static string Label(MenuChoice choice, InventoryViewOptions options, SoftwareState? cached) => choice switch
    {
        MenuChoice.InventoryGroup => Divider("Lista de programas instalados"),
        MenuChoice.ProgramsGroup => Divider("Programas"),
        MenuChoice.SystemGroup => Divider("Aplicação"),
        MenuChoice.LoadFull => "Carregar lista completa (com actualizações)",
        MenuChoice.LoadCached => $"Carregar última lista ({CachedLabel(cached)})",
        MenuChoice.Filters => FiltersLabel(options),
        MenuChoice.Install => "Instalar programa",
        MenuChoice.Packages => "Pacotes de Programas",
        MenuChoice.About => "Sobre",
        _ => "Sair",
    };

    /// <summary>
    /// Menu entry for the filters dialog: summarizes the active filter state (mode and updates toggle) so
    /// the operator sees what the inventory list will show without opening the dialog.
    /// </summary>
    internal static string FiltersLabel(InventoryViewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return $"[grey]Filtros:[/] {Markup.Escape(InventoryFilter.Summary(options))}";
    }

    private static string CachedLabel(SoftwareState? cached)
        => cached is null
            ? "sem lista guardada"
            : $"obtida em {Tables.Timestamp(cached.CapturedAt)}";

    private static string Divider(string title) => $"[grey]── {Markup.Escape(title)} ──[/]";
}
