using Microsoft.Extensions.DependencyInjection;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Startup;

namespace MotorDArranque.Tui.Tests;

public class CompositionRootTests
{
    private static ServiceProvider Build() => new ServiceCollection()
        .AddMotorDArranque()
        .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

    [Fact]
    public void AddMotorDArranque_ResolvesEveryScreenAndTheMenu()
    {
        using ServiceProvider provider = Build();

        Assert.NotNull(provider.GetRequiredService<MainMenu>());
        Assert.NotNull(provider.GetRequiredService<InventoryScreen>());
        Assert.NotNull(provider.GetRequiredService<InventoryFilterScreen>());
        Assert.NotNull(provider.GetRequiredService<InstallScreen>());
        Assert.NotNull(provider.GetRequiredService<PackagesScreen>());
        Assert.NotNull(provider.GetRequiredService<PackageBuilderScreen>());
        Assert.NotNull(provider.GetRequiredService<AboutScreen>());
        Assert.NotNull(provider.GetRequiredService<WingetStartupChecks>());
    }

    [Fact]
    public void AddMotorDArranque_ExposesTheOneWingetAdapterAsToolAndCatalog()
    {
        using ServiceProvider provider = Build();

        object tool = provider.GetRequiredService<ISoftwareTool>();
        object catalog = provider.GetRequiredService<ISoftwareCatalog>();

        Assert.Same(tool, catalog);
    }

    [Fact]
    public void AddMotorDArranque_SharesOneInventoryCacheAndViewOptions()
    {
        using ServiceProvider provider = Build();

        InventoryCache cache = provider.GetRequiredService<InventoryCache>();
        Assert.Same(cache, provider.GetRequiredService<InventoryCache>());
        Assert.Equal(AppPaths.InventoryCacheFile, cache.Path);

        InventoryViewOptions options = provider.GetRequiredService<InventoryViewOptions>();
        Assert.Same(options, provider.GetRequiredService<InventoryViewOptions>());
        Assert.Equal(InventoryFilterMode.InstalledByWingetOrStore, options.Mode);
        Assert.False(options.HasAvailableUpdatesOnly);
    }

    [Fact]
    public void AddMotorDArranque_WiresTheCancelPlumbingAsOneSingleton()
    {
        using ServiceProvider provider = Build();

        OperationCanceller canceller = provider.GetRequiredService<OperationCanceller>();
        Assert.Same(canceller, provider.GetRequiredService<OperationCanceller>());
        Assert.IsType<ConsoleInterruptSource>(provider.GetRequiredService<IConsoleInterruptSource>());
        Assert.IsType<WindowsConsoleInputInjector>(provider.GetRequiredService<IConsoleInputInjector>());
    }

    [Fact]
    public void AddMotorDArranque_ResolvesTheInstallFlowWithTheCatalogAndTheSharedCanceller()
    {
        using ServiceProvider provider = Build();

        // InstallScreen takes ISoftwareCatalog + PackageOperations + OperationCanceller: resolving it with
        // ValidateOnBuild proves the search-backed install flow is wired, not the old id prompt.
        InstallScreen screen = provider.GetRequiredService<InstallScreen>();
        Assert.Same(screen, provider.GetRequiredService<InstallScreen>());
        Assert.NotNull(provider.GetRequiredService<ISoftwareCatalog>());
        Assert.NotNull(provider.GetRequiredService<OperationCanceller>());
    }

    [Fact]
    public void AddMotorDArranque_WiresTheInventoryLoaderToTheSharedViewOptions()
    {
        using ServiceProvider provider = Build();
        InventoryLoader loader = provider.GetRequiredService<InventoryLoader>();
        InventoryViewOptions options = provider.GetRequiredService<InventoryViewOptions>();

        // The default radio mode scopes the lookups to the packages proven installed by WinGet/Store.
        Assert.True(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);

        // Flipping the shared options (the filters dialog does this in place) changes the next load's scope.
        options.Mode = InventoryFilterMode.ManagedByWingetOrStore;

        Assert.False(loader.CurrentOptions().ResolveOnlyInstalledByWingetOrStore);
    }
}
