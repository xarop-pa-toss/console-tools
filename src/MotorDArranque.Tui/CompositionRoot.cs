using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Processes;
using MotorDArranque.Core.Tools;
using MotorDArranque.Core.Winget;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Logging;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Startup;

namespace MotorDArranque.Tui;

/// <summary>
/// Composition root of the TUI: the one place where Core's raw-winget adapter, the file-only logger and the
/// screens are wired together.
/// </summary>
/// <remarks>
/// <para>
/// The TUI is a thin consumer of Core (D0): the only winget implementation it knows is Core's raw-winget
/// adapter (D0c), child processes go through Core's <see cref="IProcessRunner"/>, and the terminal belongs to
/// Spectre alone (D0b) — logs go to a file and nothing else writes to the console. The graph lives here
/// rather than in <c>Program.cs</c> so a test can resolve it and catch a missing registration without a
/// manual smoke test. The winget adapter is registered once and exposed as both <see cref="ISoftwareTool"/>
/// and <see cref="ISoftwareCatalog"/> — one source of truth for the tool. On Windows the registry-backed
/// install-marker source is registered here and handed to the winget adapter and the inventory cache (the
/// only two places that need install provenance); Core stays headless and the tests never touch the registry.
/// The inventory loader is wired explicitly with the shared <see cref="InventoryViewOptions"/> so the active
/// radio filter decides each load's catalog lookup scope.
/// </para>
/// <para>
/// The <see cref="OperationCanceller"/> is wired here with the console-backed key probe, interrupt source
/// and Esc input injector; <c>Program.cs</c> attaches it to <see cref="Console.CancelKeyPress"/> once.
/// Resolving the canceller never touches the console, so the composition tests stay headless.
/// </para>
/// </remarks>
public static class CompositionRoot
{
    /// <summary>Adds the TUI's logger, tool adapters, screens and menu to <paramref name="services"/>.</summary>
    public static IServiceCollection AddMotorDArranque(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new FileLoggerProvider(AppPaths.LogDirectory));
        });

        services.AddSingleton<IProcessRunner, ProcessRunner>();

        // Cancellation (Ctrl+C anywhere; "q" while an operation runs): an operation scope cancels the running
        // work, an idle Ctrl+C cancels the active prompt like Esc. The abstraction seams are registered so
        // tests can substitute them; the production implementations wrap System.Console lazily (resolving this
        // graph never touches the console).
        services.AddSingleton<ICancelKeyProbe, ConsoleCancelKeyProbe>();
        services.AddSingleton<IConsoleInterruptSource, ConsoleInterruptSource>();
        services.AddSingleton<IConsoleInputInjector, WindowsConsoleInputInjector>();
        services.AddSingleton(sp => new OperationCanceller(
            sp.GetRequiredService<ICancelKeyProbe>(),
            sp.GetRequiredService<IConsoleInterruptSource>(),
            sp.GetRequiredService<IConsoleInputInjector>()));

        // Registry access is Windows-only; on any other platform the cache still gets the msstore source
        // rule and the adapter runs without ARP markers.
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IWingetInstallMarkerSource, WindowsRegistryInstallMarkerSource>();
        }

        services.AddSingleton(sp => new WingetSoftwareTool(
            sp.GetRequiredService<IProcessRunner>(),
            options: null,
            installMarkers: sp.GetService<IWingetInstallMarkerSource>()));
        services.AddSingleton<ISoftwareTool>(serviceProvider => serviceProvider.GetRequiredService<WingetSoftwareTool>());
        services.AddSingleton<ISoftwareCatalog>(serviceProvider => serviceProvider.GetRequiredService<WingetSoftwareTool>());

        services.AddSingleton<MenuHandler>();
        services.AddSingleton<WingetStartupChecks>();
        services.AddSingleton(sp => new InventoryCache(
            AppPaths.InventoryCacheFile,
            sp.GetRequiredService<ILogger<InventoryCache>>(),
            sp.GetService<IWingetInstallMarkerSource>()));
        services.AddSingleton<InventoryViewOptions>();
        // The loader reads the shared per-session view options to scope each load's catalog lookups to the
        // active radio filter (installed-by WinGet/Store → proven packages only) — same instance the filters
        // dialog edits, the inventory screen filters with and the main menu summarizes.
        services.AddSingleton(sp => new InventoryLoader(
            sp.GetRequiredService<ISoftwareTool>(),
            sp.GetRequiredService<ILogger<InventoryLoader>>(),
            sp.GetRequiredService<InventoryViewOptions>(),
            sp.GetRequiredService<OperationCanceller>()));
        services.AddSingleton<PackageOperations>();
        services.AddSingleton<InventoryFilterScreen>();
        services.AddSingleton<InventoryScreen>();
        services.AddSingleton<InstallScreen>();
        services.AddSingleton<PackageBuilderScreen>();
        services.AddSingleton<PackagesScreen>();
        services.AddSingleton<AboutScreen>();
        services.AddSingleton<MainMenu>();

        return services;
    }
}
