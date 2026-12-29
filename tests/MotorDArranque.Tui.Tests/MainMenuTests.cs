using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the main menu's flow-failure mapping: a cancelled flow is an informational notice and the loop
/// keeps running; only an unexpected exception becomes a failed result.
/// </summary>
public class MainMenuTests
{
    [Fact]
    public async Task RunChoiceGuarded_CancelledFlow_BecomesAnInformationalNotice()
    {
        UiResult result = await MainMenu.RunChoiceGuardedAsync(
            MainMenu.MenuChoice.LoadFull,
            () => Task.FromException<UiResult>(new OperationCanceledException()),
            _ => "Carregar lista completa (com actualizações)",
            NullLogger.Instance);

        Assert.True(result.Succeeded);
        Assert.Equal(MainMenu.CancelledNotice, result.Information);
        Assert.Null(result.Error);
        Assert.Null(result.Warning);
        Assert.Empty(result.ItemOutcomes);
        Assert.True(result.Pause);
    }

    [Fact]
    public async Task RunChoiceGuarded_UnexpectedException_IsAFailedResultNamingTheChoice()
    {
        UiResult result = await MainMenu.RunChoiceGuardedAsync(
            MainMenu.MenuChoice.Install,
            () => Task.FromException<UiResult>(new InvalidOperationException("boom")),
            _ => "Instalar programa",
            NullLogger.Instance);

        Assert.False(result.Succeeded);
        Assert.Contains("Instalar programa", result.Error);
        Assert.Contains("boom", result.Error);
        Assert.NotEqual(MainMenu.CancelledNotice, result.Information);
    }

    [Fact]
    public async Task RunChoiceGuarded_SuccessfulFlow_PassesTheResultThrough()
    {
        UiResult expected = UiResult.Ok("feito");

        UiResult result = await MainMenu.RunChoiceGuardedAsync(
            MainMenu.MenuChoice.About,
            () => Task.FromResult(expected),
            _ => "Sobre",
            NullLogger.Instance);

        Assert.Same(expected, result);
    }
}
