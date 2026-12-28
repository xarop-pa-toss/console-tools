using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// The main menu loop.
/// </summary>
/// <remarks>
/// Each iteration clears the screen, shows the menu, runs exactly one flow and hands that flow's single
/// <see cref="UiResult"/> to <see cref="MenuHandler"/>. Screens never call each other (no mutual recursion)
/// and never render their own outcome, so each result is handled exactly once. The menu choices are an
/// enum with an explicit label map, so a choice can no longer fall through to a dead branch.
/// </remarks>
public sealed class MainMenu(
    MenuHandler menuHandler,
    InventoryScreen inventoryScreen,
    InstallScreen installScreen,
    PackagesScreen packagesScreen,
    AboutScreen aboutScreen,
    ILogger<MainMenu> logger)
{
    private enum MenuChoice
    {
        Inventory,
        Install,
        Packages,
        About,
        Exit,
    }

    /// <summary>Runs the menu loop until the operator exits.</summary>
    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            AnsiConsole.Clear();
            ConsoleUtils.PrintLogo();

            MenuChoice choice = AnsiConsole.Prompt(
                new SelectionPrompt<MenuChoice>()
                    .Title("[bold]Operações[/]")
                    .PageSize(10)
                    .WrapAround()
                    .AddChoices(Enum.GetValues<MenuChoice>())
                    .UseConverter(Label)
                    .HighlightStyle(Styles.Highlight));

            if (choice == MenuChoice.Exit)
            {
                logger.LogInformation("Main menu: exit requested.");
                return;
            }

            logger.LogInformation("Main menu: {Choice} selected.", choice);

            UiResult result;
            try
            {
                result = await RunChoiceAsync(choice, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // One failing flow must not take the whole menu down; report it and keep the loop alive.
                logger.LogError(ex, "Main menu: choice {Choice} failed unexpectedly.", choice);
                result = UiResult.Failure($"Erro inesperado em '{Label(choice)}': {ex.Message}");
            }

            menuHandler.Handle(result);
        }
    }

    private Task<UiResult> RunChoiceAsync(MenuChoice choice, CancellationToken cancellationToken) => choice switch
    {
        MenuChoice.Inventory => inventoryScreen.RunAsync(cancellationToken),
        MenuChoice.Install => installScreen.RunAsync(cancellationToken),
        MenuChoice.Packages => packagesScreen.RunAsync(cancellationToken),
        MenuChoice.About => aboutScreen.RunAsync(cancellationToken),
        _ => Task.FromResult(UiResult.Nothing()),
    };

    private static string Label(MenuChoice choice) => choice switch
    {
        MenuChoice.Inventory => "Lista de programas instalados",
        MenuChoice.Install => "Instalar programa",
        MenuChoice.Packages => "Pacotes de Programas",
        MenuChoice.About => "Sobre",
        _ => "Sair",
    };
}
