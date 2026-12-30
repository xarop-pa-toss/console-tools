using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Tui.Cancellation;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the "Pacotes de Programas" submenu prompt: Esc (and therefore Ctrl+C) returns to the main menu
/// without running any export/import operation.
/// </summary>
[Collection("AnsiConsole")]
public class PackagesScreenTests
{
    private static PackagesScreen CreateScreen(FakeSoftwareTool tool, OperationCanceller canceller)
    {
        var viewOptions = new InventoryViewOptions();
        var loader = new InventoryLoader(tool, NullLogger<InventoryLoader>.Instance, viewOptions, canceller);
        var builder = new PackageBuilderScreen(
            loader,
            tool,
            viewOptions,
            canceller,
            NullLogger<PackageBuilderScreen>.Instance);
        return new PackagesScreen(tool, builder, canceller, NullLogger<PackagesScreen>.Instance);
    }

    [Fact]
    public async Task RunAsync_EscapeAtTheSubmenu_ReturnsToTheMenuWithoutRunningAnyOperation()
    {
        using var host = new TestConsoleHost();
        host.Console.Input.PushKey(ConsoleKey.Escape);
        var tool = new FakeSoftwareTool(); // no handlers: any export/import would throw loudly
        PackagesScreen screen = CreateScreen(tool, TestCanceller.Quiet());

        UiResult result = await screen.RunAsync();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Null(result.Information);
        Assert.Null(result.Error);
        Assert.Contains("Esc volta ao menu principal", host.Console.Output);
        Assert.Contains("Exportar manifesto dos pacotes instalados", host.Console.Output);
    }
}
