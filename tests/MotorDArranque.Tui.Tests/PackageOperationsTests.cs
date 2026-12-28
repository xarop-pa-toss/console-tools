using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;

namespace MotorDArranque.Tui.Tests;

public class PackageOperationsTests
{
    [Fact]
    public void Summarize_AllSucceeded_IsSuccessfulAndReportsTheCount()
    {
        var outcomes = new[]
        {
            new ItemOutcome { Id = "Git.Git", Succeeded = true },
            new ItemOutcome { Id = "7zip.7zip", Succeeded = true },
        };

        UiResult result = PackageOperations.Summarize(SoftwareOperationKind.Upgrade, outcomes);

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Contains("2 de 2", result.Information);
        Assert.Equal(2, result.ItemOutcomes.Count);
        Assert.True(result.Pause);
    }

    [Fact]
    public void Summarize_WithAFailure_IsAFailedResultCarryingBothCounts()
    {
        var outcomes = new[]
        {
            new ItemOutcome { Id = "Git.Git", Succeeded = true },
            new ItemOutcome { Id = "7zip.7zip", Succeeded = false, Detail = "No packages found" },
        };

        UiResult result = PackageOperations.Summarize(SoftwareOperationKind.Uninstall, outcomes);

        Assert.False(result.Succeeded);
        Assert.Contains("1 de 2", result.Error);
        Assert.Contains("1 de 2", result.Information);
        Assert.Equal(outcomes, result.ItemOutcomes);
    }

    [Fact]
    public void Nothing_HasNoPauseAndNoMessages()
    {
        UiResult result = UiResult.Nothing();

        Assert.True(result.Succeeded);
        Assert.False(result.Pause);
        Assert.Null(result.Information);
        Assert.Null(result.Warning);
        Assert.Null(result.Error);
        Assert.Empty(result.ItemOutcomes);
    }

    [Fact]
    public void Failure_CarriesTheErrorAndIsNotSuccessful()
    {
        UiResult result = UiResult.Failure("falhou", "info", "aviso");

        Assert.False(result.Succeeded);
        Assert.Equal("falhou", result.Error);
        Assert.Equal("info", result.Information);
        Assert.Equal("aviso", result.Warning);
    }
}
