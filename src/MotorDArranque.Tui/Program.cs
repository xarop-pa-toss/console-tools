using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MotorDArranque.Tui;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Startup;
using Spectre.Console;

// Entry point only: the service graph lives in CompositionRoot.AddMotorDArranque (covered by tests), so
// this file just builds the provider, runs the startup checks and hands control to the main menu.
var services = new ServiceCollection().AddMotorDArranque();

using ServiceProvider provider = services.BuildServiceProvider();
ILogger logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Program");

try
{
    var startupChecks = provider.GetRequiredService<WingetStartupChecks>();
    if (!await startupChecks.RunAsync())
    {
        return 0;
    }

    var mainMenu = provider.GetRequiredService<MainMenu>();
    await mainMenu.RunAsync();
    return 0;
}
catch (OperationCanceledException)
{
    logger.LogInformation("Application cancelled by the operator.");
    return 0;
}
catch (Exception ex)
{
    logger.LogCritical(ex, "Unhandled exception; the application is stopping.");
    AnsiConsole.WriteException(ex, ExceptionFormats.ShortenEverything);
    return 1;
}
