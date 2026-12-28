using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Processes;
using MotorDArranque.Core.Tools;
using MotorDArranque.Core.Winget;
using MotorDArranque.Tui;
using MotorDArranque.Tui.Logging;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Startup;
using Spectre.Console;

// Composition root. The TUI is a thin consumer of Core (D0): the only winget implementation it knows is
// Core's raw-winget adapter (D0c), child processes go through Core's IProcessRunner, and the terminal
// belongs to Spectre alone (D0b) — logs go to a file and nothing else writes to the console.
var services = new ServiceCollection();

services.AddLogging(builder =>
{
    builder.ClearProviders();
    builder.SetMinimumLevel(LogLevel.Information);
    builder.AddProvider(new FileLoggerProvider(AppPaths.LogDirectory));
});

services.AddSingleton<IProcessRunner, ProcessRunner>();
services.AddSingleton<WingetSoftwareTool>();
services.AddSingleton<ISoftwareTool>(serviceProvider => serviceProvider.GetRequiredService<WingetSoftwareTool>());
services.AddSingleton<ISoftwareCatalog>(serviceProvider => serviceProvider.GetRequiredService<WingetSoftwareTool>());

services.AddSingleton<MenuHandler>();
services.AddSingleton<WingetStartupChecks>();
services.AddSingleton(sp => new InventoryCache(AppPaths.InventoryCacheFile, sp.GetRequiredService<ILogger<InventoryCache>>()));
services.AddSingleton<InventoryViewOptions>();
services.AddSingleton<InventoryLoader>();
services.AddSingleton<PackageOperations>();
services.AddSingleton<InventoryScreen>();
services.AddSingleton<InstallScreen>();
services.AddSingleton<PackageBuilderScreen>();
services.AddSingleton<PackagesScreen>();
services.AddSingleton<AboutScreen>();
services.AddSingleton<MainMenu>();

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
