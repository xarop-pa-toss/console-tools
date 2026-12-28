using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Modulos;
using MotorDArranque.Tui;
using MotorDArranque.Tui.Logging;
using Spectre.Console;
using WGetNET;
using MotorDArranque.Tui.Utils;


// DI SETUP
var services = new ServiceCollection();

// Logs go to a file only: the terminal belongs to Spectre (D0b).
services.AddLogging(s =>
{
    s.ClearProviders();
    s.SetMinimumLevel(LogLevel.Information);
    s.AddProvider(new FileLoggerProvider(AppPaths.LogDirectory));
});
services.AddSingleton<WinGet>();
services.AddSingleton<WinGetPackageManager>();
services.AddSingleton<WingetStartup>();
services.AddSingleton<Modulos>();
services.AddSingleton<MenuHandler>();

var provider = services.BuildServiceProvider();
var modulos = provider.GetRequiredService<Modulos>();
var logger = provider.GetRequiredService<ILogger<Program>>();

// VERIFICA ESTADO WINGET 
var checks = provider.GetRequiredService<WingetStartup>();
checks.RunStartupVerif();

// CRIA PASTAS
Directory.CreateDirectory(AppPaths.AppDirectory);

//Menu loop
// ├─ try
// │   └─ Menu.RunAsync
// │       └─ Command.Run → Result (expected)
// │       └─ throws Exception (unexpected)
// ├─ catch UserFriendlyException → warn + message
// └─ catch Exception → critical + exit

// TODO: Criar UserFriendlyException

while (true)
{
    try
    {
        AnsiConsole.Clear();
        await modulos.MainMenuAsync();
    }
    catch(Exception ex)
    {
        AnsiConsole.WriteException(ex, ExceptionFormats.ShortenEverything);
        return;
    }
}
