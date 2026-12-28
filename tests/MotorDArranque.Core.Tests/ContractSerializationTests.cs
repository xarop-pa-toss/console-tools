using System.Text.Json;
using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Core.Transport;

namespace MotorDArranque.Core.Tests;

public class ContractSerializationTests
{
    private static readonly DateTimeOffset Instant = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Job_RoundTrips_WithStringEnumsAndDictionaryArguments()
    {
        var job = new Job
        {
            Id = "job-1",
            Request = new OperationRequest
            {
                ToolId = "winget",
                Operation = SoftwareOperations.Install,
                Arguments = new Dictionary<string, string> { ["id"] = "Git.Git" },
            },
            Status = JobStatus.Failed,
            CreatedAt = Instant.AddMinutes(-1),
            StartedAt = Instant.AddSeconds(-30),
            CompletedAt = Instant,
            Result = new JobResult
            {
                JobId = "job-1",
                Status = JobStatus.Failed,
                Error = new OperationError
                {
                    Code = OperationErrorCode.PermissionDenied,
                    Message = "Requires administrator privileges.",
                    Detail = "winget exit code -1978335207",
                },
                Summary = "Install failed.",
                CompletedAt = Instant,
            },
        };

        string json = JsonSerializer.Serialize(job);

        Assert.Contains("\"Status\":\"Failed\"", json);
        Assert.Contains("\"Code\":\"PermissionDenied\"", json);

        Job? copy = JsonSerializer.Deserialize<Job>(json);
        Assert.NotNull(copy);
        Assert.Equal("job-1", copy!.Id);
        Assert.Equal("winget", copy.Request.ToolId);
        Assert.Equal(SoftwareOperations.Install, copy.Request.Operation);
        Assert.Equal("Git.Git", copy.Request.Arguments["id"]);
        Assert.Equal(JobStatus.Failed, copy.Status);
        Assert.Equal(job.CreatedAt, copy.CreatedAt);
        Assert.Equal(job.StartedAt, copy.StartedAt);
        Assert.Equal(job.CompletedAt, copy.CompletedAt);
        Assert.Equal(job.Result, copy.Result);
    }

    [Fact]
    public void Job_DefaultsToQueuedStatusAndEmptyArguments()
    {
        var job = new Job();

        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Empty(job.Request.Arguments);
        Assert.Null(job.Result);
    }

    [Fact]
    public void SoftwareState_RoundTrips_AndOmitsComputedProperties()
    {
        var state = new SoftwareState
        {
            ToolId = "winget",
            CapturedAt = Instant,
            Items =
            [
                new SoftwareItem
                {
                    Id = "Git.Git",
                    Name = "Git",
                    InstalledVersion = SoftwareVersion.Parse("2.47.1"),
                    AvailableVersion = SoftwareVersion.Parse("2.48.0"),
                    Source = "winget",
                },
                new SoftwareItem
                {
                    Id = "Catalog.Only",
                    InstalledVersion = null,
                    AvailableVersion = SoftwareVersion.Parse("1.0"),
                },
                new SoftwareItem
                {
                    Id = "Unknown.Installed",
                    InstalledVersion = SoftwareVersion.Unknown,
                },
            ],
        };

        string json = JsonSerializer.Serialize(state);

        Assert.DoesNotContain("UpdateAvailable", json);
        Assert.DoesNotContain("IsInstalled", json);

        SoftwareState? copy = JsonSerializer.Deserialize<SoftwareState>(json);
        Assert.NotNull(copy);
        Assert.Equal("winget", copy!.ToolId);
        Assert.Equal(Instant, copy.CapturedAt);
        Assert.Equal(3, copy.Items.Count);

        SoftwareItem git = copy.Items[0];
        Assert.Equal("Git.Git", git.Id);
        Assert.Equal("Git", git.Name);
        Assert.Equal("2.47.1", git.InstalledVersion!.Raw);
        Assert.Equal("2.48.0", git.AvailableVersion!.Raw);
        Assert.Equal("winget", git.Source);
        Assert.True(git.IsInstalled);
        Assert.True(git.UpdateAvailable);

        Assert.False(copy.Items[1].IsInstalled);
        Assert.Null(copy.Items[1].InstalledVersion);
        Assert.False(copy.Items[1].UpdateAvailable);

        Assert.True(copy.Items[2].IsInstalled);
        Assert.False(copy.Items[2].InstalledVersion!.IsKnown);
        Assert.Null(copy.Items[2].AvailableVersion);
    }

    [Fact]
    public void SoftwareSearchResult_RoundTrips_WithVersionAndSource()
    {
        var result = new SoftwareSearchResult
        {
            Id = "Git.Git",
            Name = "Git",
            Version = SoftwareVersion.Parse("2.48.0"),
            Source = "winget",
        };

        string json = JsonSerializer.Serialize(result);
        SoftwareSearchResult? copy = JsonSerializer.Deserialize<SoftwareSearchResult>(json);

        Assert.NotNull(copy);
        Assert.Equal("Git.Git", copy!.Id);
        Assert.Equal("Git", copy.Name);
        Assert.Equal(SoftwareVersion.Parse("2.48.0"), copy.Version);
        Assert.Equal("winget", copy.Source);

        var withoutVersion = new SoftwareSearchResult { Id = "Store.App", Source = "msstore" };
        SoftwareSearchResult? unknownCopy =
            JsonSerializer.Deserialize<SoftwareSearchResult>(JsonSerializer.Serialize(withoutVersion));
        Assert.False(unknownCopy!.Version.IsKnown);
    }

    [Fact]
    public void PackageManifest_RoundTrips_WithNullableVersionAndSource()
    {
        var manifest = new PackageManifest
        {
            Name = "baseline",
            Packages =
            [
                new PackageRequirement { Id = "Git.Git", Version = SoftwareVersion.Parse("2.47.1"), Source = "winget" },
                new PackageRequirement { Id = "7zip.7zip" },
            ],
        };

        string json = JsonSerializer.Serialize(manifest);

        Assert.Contains("\"Version\":\"2.47.1\"", json);
        Assert.Contains("\"Version\":null", json);
        Assert.Contains("\"SchemaVersion\":1", json);

        PackageManifest? copy = JsonSerializer.Deserialize<PackageManifest>(json);
        Assert.NotNull(copy);
        Assert.Equal(1, copy!.SchemaVersion);
        Assert.Equal("baseline", copy.Name);
        Assert.Equal(2, copy.Packages.Count);
        Assert.Equal("Git.Git", copy.Packages[0].Id);
        Assert.Equal(SoftwareVersion.Parse("2.47.1"), copy.Packages[0].Version);
        Assert.Equal("winget", copy.Packages[0].Source);
        Assert.Equal("7zip.7zip", copy.Packages[1].Id);
        Assert.Null(copy.Packages[1].Version);
        Assert.Null(copy.Packages[1].Source);
    }

    [Fact]
    public void OperationResultGeneric_RoundTripsSuccessAndFailure()
    {
        var success = OperationResult<SoftwareOperationResult>.Success(new SoftwareOperationResult
        {
            PackageId = "Git.Git",
            Operation = SoftwareOperationKind.Upgrade,
            ExitCode = 0,
        });

        string successJson = JsonSerializer.Serialize(success);
        Assert.Contains("\"Operation\":\"Upgrade\"", successJson);

        OperationResult<SoftwareOperationResult>? successCopy =
            JsonSerializer.Deserialize<OperationResult<SoftwareOperationResult>>(successJson);
        Assert.NotNull(successCopy);
        Assert.True(successCopy!.IsSuccess);
        Assert.Null(successCopy.Error);
        Assert.Equal("Git.Git", successCopy.Value!.PackageId);
        Assert.Equal(SoftwareOperationKind.Upgrade, successCopy.Value.Operation);
        Assert.Equal(0, successCopy.Value.ExitCode);

        var failure = OperationResult<SoftwareOperationResult>.Failure(
            OperationErrorCode.NotFound, "No packages found", "winget exit code -1978335212");

        string failureJson = JsonSerializer.Serialize(failure);
        Assert.Contains("\"Code\":\"NotFound\"", failureJson);

        OperationResult<SoftwareOperationResult>? failureCopy =
            JsonSerializer.Deserialize<OperationResult<SoftwareOperationResult>>(failureJson);
        Assert.NotNull(failureCopy);
        Assert.False(failureCopy!.IsSuccess);
        Assert.Null(failureCopy.Value);
        Assert.Equal(OperationErrorCode.NotFound, failureCopy.Error!.Code);
        Assert.Equal("No packages found", failureCopy.Error.Message);
        Assert.Equal("winget exit code -1978335212", failureCopy.Error.Detail);
    }

    [Fact]
    public void OperationResultNonGeneric_RoundTripsSuccessAndFailure()
    {
        OperationResult success = OperationResult.Success();
        string successJson = JsonSerializer.Serialize(success);
        OperationResult? successCopy = JsonSerializer.Deserialize<OperationResult>(successJson);
        Assert.NotNull(successCopy);
        Assert.True(successCopy!.IsSuccess);
        Assert.Null(successCopy.Error);

        OperationResult failure = OperationResult.Failure(OperationErrorCode.Timeout, "Timed out.", "30s");
        string failureJson = JsonSerializer.Serialize(failure);
        OperationResult? failureCopy = JsonSerializer.Deserialize<OperationResult>(failureJson);
        Assert.NotNull(failureCopy);
        Assert.False(failureCopy!.IsSuccess);
        Assert.Equal(OperationErrorCode.Timeout, failureCopy.Error!.Code);
        Assert.Equal("Timed out.", failureCopy.Error.Message);
        Assert.Equal("30s", failureCopy.Error.Detail);
    }

    [Fact]
    public void AgentInfo_RoundTrips_WithSoftwareAndNonSoftwareTools()
    {
        var info = new AgentInfo
        {
            AgentId = "agent-01",
            MachineName = "PC-01",
            AgentVersion = "0.1.0",
            Tools =
            [
                new ToolDescriptor
                {
                    Id = "winget",
                    DisplayName = "WinGet",
                    Version = "1.11.0",
                    Description = "Software tool.",
                    Capabilities = [ToolCapabilities.Software],
                },
                new ToolDescriptor
                {
                    Id = "teledroid",
                    DisplayName = "TeleDroid",
                    Description = "Android device control.",
                    Capabilities = [ToolCapabilities.DeviceControl],
                },
            ],
        };

        string json = JsonSerializer.Serialize(info);
        AgentInfo? copy = JsonSerializer.Deserialize<AgentInfo>(json);

        Assert.NotNull(copy);
        Assert.Equal("agent-01", copy!.AgentId);
        Assert.Equal("PC-01", copy.MachineName);
        Assert.Equal("0.1.0", copy.AgentVersion);
        Assert.Equal(2, copy.Tools.Count);
        Assert.Equal("winget", copy.Tools[0].Id);
        Assert.Contains(ToolCapabilities.Software, copy.Tools[0].Capabilities);
        Assert.Equal("teledroid", copy.Tools[1].Id);
        Assert.Contains(ToolCapabilities.DeviceControl, copy.Tools[1].Capabilities);
        Assert.DoesNotContain(ToolCapabilities.Software, copy.Tools[1].Capabilities);
    }

    [Fact]
    public void ToolProgressAndToolOperationResult_RoundTrip()
    {
        var progress = new ToolProgress
        {
            PackageId = "Git.Git",
            Message = "Available version resolved.",
            Completed = 1,
            Total = 2,
        };
        ToolProgress? progressCopy = JsonSerializer.Deserialize<ToolProgress>(JsonSerializer.Serialize(progress));
        Assert.Equal(progress, progressCopy);

        var operationResult = new ToolOperationResult
        {
            ToolId = "winget",
            Operation = SoftwareOperations.Install,
            Message = "Done.",
            Output = new Dictionary<string, string> { ["packageId"] = "Git.Git", ["exitCode"] = "0" },
        };
        ToolOperationResult? resultCopy =
            JsonSerializer.Deserialize<ToolOperationResult>(JsonSerializer.Serialize(operationResult));
        Assert.NotNull(resultCopy);
        Assert.Equal("winget", resultCopy!.ToolId);
        Assert.Equal(SoftwareOperations.Install, resultCopy.Operation);
        Assert.Equal("Done.", resultCopy.Message);
        Assert.Equal("Git.Git", resultCopy.Output["packageId"]);
        Assert.Equal("0", resultCopy.Output["exitCode"]);
    }
}
