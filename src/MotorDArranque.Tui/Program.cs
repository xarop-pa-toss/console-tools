using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MotorDArranque.Tui;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Startup;
using Spectre.Console;

// Entry point only: the service graph lives in CompositionRoot.AddMotorDArranque (covered by tests), so
// this file just builds the provider, attaches the Ctrl+C interrupt, runs the startup checks and hands
// control to the main menu.
var services = new ServiceCollection().AddMotorDArranque();

using ServiceProvider provider = services.BuildServiceProvider();
ILogger logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Program");

// Ctrl+C never terminates the app: the interrupt cancels the operation running at that moment, or — at
// idle — cancels the prompt the operator is sitting in, exactly like Esc/back. The operator leaves through
// the main menu's "Sair".
OperationCanceller canceller = provider.GetRequiredService<OperationCanceller>();
using IDisposable consoleInterrupt = canceller.AttachToConsole();

try
{
    var startupChecks = provider.GetRequiredService<WingetStartupChecks>();
    bool ready;
    try
    {
        ready = await startupChecks.RunAsync();
    }
    catch (OperationCanceledException)
    {
        // Startup is the one place without a menu to return to: cancelling it exits cleanly.
        logger.LogInformation("Startup checks cancelled by the operator.");
        return 0;
    }

    if (!ready)
    {
        return 0;
    }

    var mainMenu = provider.GetRequiredService<MainMenu>();
    await mainMenu.RunAsync();
    return 0;
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Unhandled exception; the application is stopping.");
    AnsiConsole.WriteException(ex, ExceptionFormats.ShortenEverything);
    return 1;
}
