using Microsoft.Extensions.Logging;
using MotorDArranque.Tui.Rendering;
using MotorDArranque.Tui.Utils;
using Spectre.Console;

namespace MotorDArranque.Tui.Presentation;

/// <summary>
/// The single place where a flow's <see cref="UiResult"/> becomes output: it logs each message at its own
/// level, draws the matching Spectre panel, prints the per-item outcome table and pauses once.
/// </summary>
/// <remarks>
/// Flows never render their own outcome — they return a <see cref="UiResult"/> and the main menu hands it
/// here exactly once. That is the fix for the old double handling, where a screen and the main menu both
/// passed the same result through the handler, and for <c>MyLogInfo</c> being used for errors.
/// </remarks>
public sealed class MenuHandler(ILogger<MenuHandler> logger)
{
    /// <summary>Renders and logs <paramref name="result"/>, then pauses when the result asks for it.</summary>
    public void Handle(UiResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.ItemOutcomes.Count > 0)
        {
            AnsiConsole.Write(Tables.Outcomes(result.ItemOutcomes));
            AnsiConsole.WriteLine();
            LogOutcomes(result.ItemOutcomes);
        }

        // One level per field: information -> Information/info panel, warning -> Warning/warning panel,
        // error -> Error/error panel. No message is logged at the wrong level.
        logger.WriteInfo(result.Information);
        logger.WriteWarning(result.Warning);
        logger.WriteError(result.Error);

        if (result.Pause)
        {
            ConsoleUtils.WaitForKeyPress();
        }
    }

    private void LogOutcomes(IReadOnlyList<ItemOutcome> outcomes)
    {
        foreach (ItemOutcome outcome in outcomes)
        {
            if (outcome.Succeeded)
            {
                logger.LogInformation("Package {PackageId}: succeeded. {Detail}", outcome.Id, outcome.Detail);
            }
            else
            {
                logger.LogWarning("Package {PackageId}: failed. {Detail}", outcome.Id, outcome.Detail);
            }
        }
    }
}
