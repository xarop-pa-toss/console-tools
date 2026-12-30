using Microsoft.Extensions.Logging.Abstractions;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Menus;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Tests.TestSupport;

namespace MotorDArranque.Tui.Tests;

[Collection("AnsiConsole")]
public class PackageOperationsTests
{
    private static PackageOperations CreateOperations(ISoftwareTool tool)
        => new(tool, TestCanceller.Quiet(), NullLogger<PackageOperations>.Instance);

    private static OperationResult<SoftwareOperationResult> Succeeded(SoftwarePackageRequest request, SoftwareOperationKind kind)
        => OperationResult<SoftwareOperationResult>.Success(new SoftwareOperationResult
        {
            PackageId = request.Id,
            Operation = kind,
            ExitCode = 0,
        });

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

    // ---------------------------------------------------------------- cancelled batch

    [Fact]
    public void Summarize_CancelledBatch_IsSilentAndKeepsTheCompletedOutcomes()
    {
        var batch = new PackageBatchResult
        {
            Requested = 3,
            Cancelled = true,
            Outcomes = [new ItemOutcome { Id = "Git.Git", Succeeded = true }],
        };

        UiResult result = PackageOperations.Summarize(SoftwareOperationKind.Install, batch);

        // Cancelling is the operator's own action: no failure, no notice — just the finished outcomes.
        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Null(result.Information);
        Assert.Null(result.Warning);
        Assert.Equal(batch.Outcomes, result.ItemOutcomes);
        Assert.True(result.Pause);
    }

    [Fact]
    public void Summarize_CancelledBatchWithAFailedPackage_StillReturnsSilently()
    {
        var batch = new PackageBatchResult
        {
            Requested = 4,
            Cancelled = true,
            Outcomes =
            [
                new ItemOutcome { Id = "Git.Git", Succeeded = true },
                new ItemOutcome { Id = "7zip.7zip", Succeeded = false, Detail = "No packages found" },
            ],
        };

        UiResult result = PackageOperations.Summarize(SoftwareOperationKind.Upgrade, batch);

        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Null(result.Information);
        Assert.Null(result.Warning);
        Assert.Equal(2, result.ItemOutcomes.Count);
    }

    [Fact]
    public void Summarize_CancelledBeforeAnyPackage_IsTheSilentNothingResult()
    {
        var batch = new PackageBatchResult { Requested = 2, Cancelled = true };

        UiResult result = PackageOperations.Summarize(SoftwareOperationKind.Install, batch);

        // Nothing completed: nothing to show, nothing to acknowledge.
        Assert.True(result.Succeeded);
        Assert.Null(result.Error);
        Assert.Null(result.Information);
        Assert.Null(result.Warning);
        Assert.False(result.Pause);
        Assert.Empty(result.ItemOutcomes);
    }

    [Fact]
    public async Task RunAsync_CancelledMidBatch_KeepsCompletedOutcomesAndStopsTheRemainingPackages()
    {
        using var host = new TestConsoleHost();
        using var caller = new CancellationTokenSource();
        var calls = new List<string>();
        var tool = new FakeSoftwareTool
        {
            InstallHandler = (request, _, _) =>
            {
                calls.Add(request.Id);
                if (request.Id == "Second.Pkg")
                {
                    // The operator presses Ctrl+C / "q" while the second package is running: Core kills the
                    // winget child and throws OperationCanceledException.
                    caller.Cancel();
                    throw new OperationCanceledException();
                }

                return Task.FromResult(Succeeded(request, SoftwareOperationKind.Install));
            },
        };
        PackageOperations operations = CreateOperations(tool);
        SoftwarePackageRequest[] requests =
        [
            new() { Id = "First.Pkg" },
            new() { Id = "Second.Pkg" },
            new() { Id = "Third.Pkg" },
        ];

        PackageBatchResult batch = await operations.RunAsync(SoftwareOperationKind.Install, requests, caller.Token);

        Assert.True(batch.Cancelled);
        Assert.Equal(3, batch.Requested);
        ItemOutcome outcome = Assert.Single(batch.Outcomes);
        Assert.Equal("First.Pkg", outcome.Id);
        Assert.True(outcome.Succeeded);
        // The interrupted package has no outcome and the packages after it were never started.
        Assert.Equal(new[] { "First.Pkg", "Second.Pkg" }, calls);
        Assert.Contains("q / Ctrl+C cancela", host.Console.Output);
    }

    [Fact]
    public async Task RunAsync_CancelledBeforeTheFirstPackage_CallsTheToolForNobody()
    {
        using var host = new TestConsoleHost();
        using var caller = new CancellationTokenSource();
        caller.Cancel();
        int calls = 0;
        var tool = new FakeSoftwareTool
        {
            InstallHandler = (_, _, _) =>
            {
                calls++;
                throw new InvalidOperationException("the tool must not be called once cancelled");
            },
        };
        PackageOperations operations = CreateOperations(tool);

        PackageBatchResult batch = await operations.RunAsync(
            SoftwareOperationKind.Install,
            [new SoftwarePackageRequest { Id = "First.Pkg" }, new SoftwarePackageRequest { Id = "Second.Pkg" }],
            caller.Token);

        Assert.True(batch.Cancelled);
        Assert.Equal(2, batch.Requested);
        Assert.Empty(batch.Outcomes);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task RunAsync_FailureBeforeCancellation_KeepsBothOutcomesInOrder()
    {
        using var host = new TestConsoleHost();
        using var caller = new CancellationTokenSource();
        var tool = new FakeSoftwareTool
        {
            UpgradeHandler = (request, _, _) =>
            {
                if (request.Id == "Failed.Pkg")
                {
                    return Task.FromResult(OperationResult<SoftwareOperationResult>.Failure(
                        OperationErrorCode.NotFound,
                        "No installed package found"));
                }

                if (request.Id == "Cancelled.Pkg")
                {
                    caller.Cancel();
                    throw new OperationCanceledException();
                }

                return Task.FromResult(Succeeded(request, SoftwareOperationKind.Upgrade));
            },
        };
        PackageOperations operations = CreateOperations(tool);

        PackageBatchResult batch = await operations.RunAsync(
            SoftwareOperationKind.Upgrade,
            [
                new SoftwarePackageRequest { Id = "Ok.Pkg" },
                new SoftwarePackageRequest { Id = "Failed.Pkg" },
                new SoftwarePackageRequest { Id = "Cancelled.Pkg" },
                new SoftwarePackageRequest { Id = "Never.Pkg" },
            ],
            caller.Token);

        Assert.True(batch.Cancelled);
        Assert.Equal(4, batch.Requested);
        Assert.Equal(new[] { "Ok.Pkg", "Failed.Pkg" }, batch.Outcomes.Select(outcome => outcome.Id));
        Assert.True(batch.Outcomes[0].Succeeded);
        Assert.False(batch.Outcomes[1].Succeeded);
    }

    [Fact]
    public void StatusText_CarriesTheCancelHint_AndEscapesMarkupInPackageIds()
    {
        string status = PackageOperations.StatusText(SoftwareOperationKind.Install, "Evil.[red]Pkg");

        Assert.Contains("q / Ctrl+C cancela", status);
        Assert.Contains("Evil.[[red]]Pkg", status);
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
