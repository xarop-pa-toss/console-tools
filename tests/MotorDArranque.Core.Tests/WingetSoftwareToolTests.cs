using System.Globalization;
using System.Text.Json;
using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Processes;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tests.TestSupport;
using MotorDArranque.Core.Tools;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetSoftwareToolTests
{
    private const string ExportJson = """
        {
          "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
          "CreationDate": "2026-12-28T10:00:00.000-08:00",
          "Sources": [
            {
              "Packages": [
                { "PackageIdentifier": "Git.Git", "Version": "2.47.1" },
                { "PackageIdentifier": "7zip.7zip", "Version": "24.09" }
              ],
              "SourceDetails": {
                "Argument": "https://cdn.winget.microsoft.com/cache",
                "Identifier": "Microsoft.Winget.Source_8wekyb3d8bbwe",
                "Name": "winget",
                "Type": "Microsoft.PreIndexed.Package"
              }
            }
          ]
        }
        """;

    private const string ShowGit =
        "-\r\\\r|\r/\rFound Git [Git.Git]\rVersion: 2.48.0\rPublisher: The Git Development Community\r";

    private const string Show7Zip =
        "Found 7-Zip [7zip.7zip]\r\nVersion: 24.09\r\nPublisher: Igor Pavlov\r\n";

    private static readonly Dictionary<string, string> ShowOutputs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Git.Git"] = ShowGit,
        ["7zip.7zip"] = Show7Zip,
    };

    // ---------------------------------------------------------------- descriptor

    [Fact]
    public void Descriptor_AdvertisesWingetIdentityAndSoftwareCapability()
    {
        var tool = new WingetSoftwareTool(FakeProcessRunner.FromResult(_ => WingetFake.Exit(0)));

        Assert.Equal("winget", tool.Descriptor.Id);
        Assert.Equal("WinGet", tool.Descriptor.DisplayName);
        Assert.False(string.IsNullOrWhiteSpace(tool.Descriptor.Description));
        Assert.Contains(ToolCapabilities.Software, tool.Descriptor.Capabilities);
        Assert.IsAssignableFrom<ISoftwareTool>(tool);
        Assert.IsAssignableFrom<ITool>(tool);
    }

    // ---------------------------------------------------------------- inventory

    [Fact]
    public async Task GetInventory_MergesExportWithShowLookups_AndReportsProgress()
    {
        using var temp = new TempDirectory();
        var runner = new FakeProcessRunner((request, _) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                string output = WingetFake.GetArgumentValue(request, "--output")!;
                File.WriteAllText(output, ExportJson);
                return Task.FromResult(WingetFake.Exit(0));
            }

            if (WingetFake.IsVerb(request, "show"))
            {
                string id = WingetFake.GetArgumentValue(request, "--id")!;
                return Task.FromResult(WingetFake.Exit(0, ShowOutputs[id]));
            }

            throw new InvalidOperationException($"Unexpected winget invocation: {string.Join(' ', request.Arguments)}");
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.GetInventoryAsync(progress: progress);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        SoftwareState state = result.Value!;
        Assert.Equal("winget", state.ToolId);
        Assert.NotEqual(default, state.CapturedAt);
        Assert.Equal(2, state.Items.Count);

        SoftwareItem git = Assert.Single(state.Items, item => item.Id == "Git.Git");
        Assert.Equal("Git", git.Name);
        Assert.Equal("2.47.1", git.InstalledVersion!.Raw);
        Assert.Equal("2.48.0", git.AvailableVersion!.Raw);
        Assert.Equal("winget", git.Source);
        Assert.True(git.IsInstalled);
        Assert.True(git.UpdateAvailable);

        SoftwareItem sevenZip = Assert.Single(state.Items, item => item.Id == "7zip.7zip");
        Assert.Equal("7-Zip", sevenZip.Name);
        Assert.Equal("24.09", sevenZip.AvailableVersion!.Raw);
        Assert.False(sevenZip.UpdateAvailable);

        Assert.Equal(3, runner.Requests.Count);
        ProcessRunRequest exportRequest = runner.Requests[0];
        Assert.Equal("winget", exportRequest.FileName);
        Assert.Equal(new[] { "export", "--include-versions", "--output" }, exportRequest.Arguments.Take(3));
        string exportPath = WingetFake.GetArgumentValue(exportRequest, "--output")!;
        Assert.StartsWith(temp.Path, exportPath);
        Assert.Contains("--accept-source-agreements", exportRequest.Arguments);
        Assert.Contains("--disable-interactivity", exportRequest.Arguments);
        Assert.NotNull(exportRequest.Timeout);

        foreach (ProcessRunRequest showRequest in runner.Requests.Skip(1))
        {
            Assert.Equal("show", showRequest.Arguments[0]);
            Assert.Equal("--exact", Assert.Single(showRequest.Arguments, a => a == "--exact"));
            Assert.Contains("--accept-source-agreements", showRequest.Arguments);
            Assert.Contains("--disable-interactivity", showRequest.Arguments);
        }

        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));

        IReadOnlyList<ToolProgress> events = progress.Values;
        Assert.NotEmpty(events);
        Assert.Contains(events, item => item.Message.Contains("Exporting installed packages", StringComparison.Ordinal));
        Assert.Equal(2, events.Max(item => item.Completed ?? 0));
        Assert.All(events, item => Assert.False(string.IsNullOrWhiteSpace(item.Message)));
    }

    [Fact]
    public async Task GetInventory_WhenExportReportsSuccessButWritesNothing_DoesNotReadStaleFile()
    {
        using var temp = new TempDirectory();
        string stalePath = Path.Combine(temp.Path, "stale-export.json");
        File.WriteAllText(stalePath, ExportJson);
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync();

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.IoError, result.Error!.Code);
        Assert.Contains("did not write", result.Error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ExportJson, File.ReadAllText(stalePath));
        Assert.Equal(stalePath, Assert.Single(Directory.GetFiles(temp.Path)));
    }

    [Fact]
    public async Task GetInventory_WithSourceAllowList_FiltersBeforeCatalogLookups()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions
        {
            Sources = ["  WINGET ", "", "msstore"],
            MaxDegreeOfParallelism = 1,
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Items.Count);
        Assert.Equal(
            new[] { "Git.Git", "7zip.7zip", "Store.App" },
            result.Value!.Items.Select(item => item.Id));
        Assert.DoesNotContain(result.Value!.Items, item => item.Source == "contoso");

        // One export plus one show per surviving package: the excluded source never reaches the catalog.
        List<string> shownIds = runner.Requests
            .Where(request => WingetFake.IsVerb(request, "show"))
            .Select(request => WingetFake.GetArgumentValue(request, "--id")!)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "7zip.7zip", "Git.Git", "Store.App" }, shownIds);
        Assert.Equal(4, runner.Requests.Count);
    }

    [Fact]
    public async Task GetInventory_WithNullSourceAllowList_KeepsEverySource()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { Sources = null });

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value!.Items.Count);
        Assert.Contains(result.Value!.Items, item => item.Source == "contoso");
    }

    [Fact]
    public async Task GetInventory_WithOnlyBlankSourceEntries_KeepsEverySource()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { Sources = ["", "   "] });

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value!.Items.Count);
        Assert.Contains(result.Value!.Items, item => item.Source == "contoso");
    }

    [Fact]
    public async Task GetInventory_WithSourceAllowListExcludingEverything_SkipsAllLookupsAndReturnsEmptyState()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { Sources = ["nonexistent"] });

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Items);
        Assert.Equal("winget", result.Value!.ToolId);
        Assert.Single(runner.Requests);
        Assert.True(WingetFake.IsVerb(runner.Requests[0], "export"));
    }

    [Fact]
    public async Task GetInventory_ResolveAvailableVersionsDisabled_OnlyRunsExport()
    {
        using var temp = new TempDirectory();
        var runner = ExportOnlyRunner(ExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { ResolveAvailableVersions = false });

        Assert.True(result.IsSuccess);
        Assert.Single(runner.Requests);
        Assert.Equal(2, result.Value!.Items.Count);
        Assert.All(result.Value!.Items, item =>
        {
            Assert.Null(item.AvailableVersion);
            Assert.Equal(string.Empty, item.Name);
            Assert.True(item.IsInstalled);
            Assert.False(item.UpdateAvailable);
        });
    }

    // ---------------------------------------------------------------- lookup scope (proven packages only)

    private sealed class FixedMarkerSource(params WingetInstallMarker[] markers) : IWingetInstallMarkerSource
    {
        public int ReadCount { get; private set; }

        public IReadOnlyList<WingetInstallMarker> ReadMarkers()
        {
            ReadCount++;
            return markers;
        }
    }

    [Fact]
    public async Task GetInventory_ScopedToInstalledByWingetOrStore_LooksUpOnlyTheProvenPackages()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        // Only Git.Git carries an ARP marker; Store.App is proven by its msstore source. 7zip.7zip and
        // Other.App are not proven, so they stay out of the lookup scope.
        var markers = new FixedMarkerSource(new WingetInstallMarker { PackageIdentifier = "Git.Git" });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path }, markers);
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.GetInventoryAsync(
            new SoftwareInventoryOptions
            {
                ResolveOnlyInstalledByWingetOrStore = true,
                MaxDegreeOfParallelism = 1,
            },
            progress);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, result.Value!.Items.Count);

        // Provenance is scanned once, before the lookups, and the scope reuses that scan (no second pass).
        Assert.Equal(1, markers.ReadCount);

        // The snapshot is still complete; only the catalog lookups are narrowed.
        List<string> shownIds = runner.Requests
            .Where(request => WingetFake.IsVerb(request, "show"))
            .Select(request => WingetFake.GetArgumentValue(request, "--id")!)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "Git.Git", "Store.App" }, shownIds);
        Assert.Equal(3, runner.Requests.Count); // one export plus two show lookups

        SoftwareItem git = Assert.Single(result.Value.Items, item => item.Id == "Git.Git");
        Assert.Equal("2.0", git.AvailableVersion!.Raw);
        Assert.Equal("Git.Git", git.Name);
        Assert.True(git.InstalledByWingetOrStore);

        SoftwareItem store = Assert.Single(result.Value.Items, item => item.Id == "Store.App");
        Assert.Equal("2.0", store.AvailableVersion!.Raw);
        Assert.True(store.InstalledByWingetOrStore);

        foreach (string unprovenId in new[] { "7zip.7zip", "Other.App" })
        {
            SoftwareItem skipped = Assert.Single(result.Value.Items, item => item.Id == unprovenId);
            Assert.Null(skipped.AvailableVersion);
            Assert.Equal(string.Empty, skipped.Name);
            Assert.False(skipped.InstalledByWingetOrStore);
            Assert.False(skipped.UpdateAvailable);
            Assert.NotNull(skipped.InstalledVersion);
        }

        // The counted progress total is the lookup scope, not the export size: two lookups of two packages.
        IReadOnlyList<ToolProgress> lookups = progress.Values
            .Where(item => item.PackageId is not null)
            .ToList();
        Assert.Equal(2, lookups.Count);
        Assert.All(lookups, item => Assert.Equal(2, item.Total));
        Assert.Equal(2, lookups.Max(item => item.Completed ?? 0));
        Assert.DoesNotContain(progress.Values, item => item.PackageId is "7zip.7zip" or "Other.App");
    }

    [Fact]
    public async Task GetInventory_DefaultOptions_StillLookUpEveryExportedPackage()
    {
        using var temp = new TempDirectory();
        var runner = MultiSourceRunner(MultiSourceExportJson);
        var markers = new FixedMarkerSource(new WingetInstallMarker { PackageIdentifier = "Git.Git" });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path }, markers);

        var result = await tool.GetInventoryAsync();

        // The scope is opt-in: the default request resolves every exported package, as before.
        Assert.False(new SoftwareInventoryOptions().ResolveOnlyInstalledByWingetOrStore);
        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "7zip.7zip", "Git.Git", "Other.App", "Store.App" },
            runner.Requests
                .Where(request => WingetFake.IsVerb(request, "show"))
                .Select(request => WingetFake.GetArgumentValue(request, "--id")!)
                .OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(5, runner.Requests.Count); // one export plus four show lookups
        Assert.All(result.Value!.Items, item => Assert.NotNull(item.AvailableVersion));
    }

    [Fact]
    public async Task GetInventory_ScopedWithNoProvenPackage_SkipsEveryLookupAndStillSucceeds()
    {
        using var temp = new TempDirectory();
        // ExportOnlyRunner throws if anything but the export runs: a single show lookup would fail the test.
        var runner = ExportOnlyRunner(ExportJson);
        var tool = new WingetSoftwareTool(
            runner,
            new WingetOptions { TempDirectory = temp.Path },
            new FixedMarkerSource());
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.GetInventoryAsync(
            new SoftwareInventoryOptions { ResolveOnlyInstalledByWingetOrStore = true },
            progress);

        Assert.True(result.IsSuccess);
        Assert.Single(runner.Requests);
        Assert.True(WingetFake.IsVerb(runner.Requests[0], "export"));
        Assert.Equal(2, result.Value!.Items.Count);
        Assert.All(result.Value!.Items, item =>
        {
            Assert.Null(item.AvailableVersion);
            Assert.Equal(string.Empty, item.Name);
            Assert.True(item.IsInstalled);
            Assert.False(item.UpdateAvailable);
        });
        Assert.Contains(progress.Values, item => item.Message.Contains("skipped", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetInventory_WhenShowFails_LeavesItemUnresolvedAndInventorySucceeds()
    {
        using var temp = new TempDirectory();
        var runner = new FakeProcessRunner((request, _) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, ExportJson);
                return Task.FromResult(WingetFake.Exit(0));
            }

            string id = WingetFake.GetArgumentValue(request, "--id")!;
            if (id == "Git.Git")
            {
                return Task.FromResult(WingetFake.Exit(0, ShowGit));
            }

            return Task.FromResult(WingetFake.Exit(-1978335209, stderr: "No manifest found matching the criteria."));
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync();

        Assert.True(result.IsSuccess);
        SoftwareItem git = Assert.Single(result.Value!.Items, item => item.Id == "Git.Git");
        Assert.Equal("Git", git.Name);
        Assert.Equal("2.48.0", git.AvailableVersion!.Raw);

        SoftwareItem failed = Assert.Single(result.Value!.Items, item => item.Id == "7zip.7zip");
        Assert.Equal(string.Empty, failed.Name);
        Assert.Null(failed.AvailableVersion);
        Assert.Equal("24.09", failed.InstalledVersion!.Raw);
        Assert.False(failed.UpdateAvailable);
        Assert.Equal(3, runner.Requests.Count);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public async Task GetInventory_WhenExportFails_ReturnsMappedErrorWithoutLookups()
    {
        using var temp = new TempDirectory();
        var runner = FakeProcessRunner.FromResult(_ =>
            WingetFake.Exit(-1978335212, stderr: "No packages found matching input criteria."));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.NotFound, result.Error!.Code);
        Assert.Equal("No packages found", result.Error.Message);
        Assert.Contains("-1978335212", result.Error.Detail);
        Assert.Contains("No packages found matching input criteria.", result.Error.Detail);
        Assert.Single(runner.Requests);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public async Task GetInventory_WhenExportWritesInvalidJson_ReturnsParseError()
    {
        using var temp = new TempDirectory();
        var runner = ExportOnlyRunner("not json at all");
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ParseError, result.Error!.Code);
        Assert.Single(runner.Requests);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public async Task GetInventory_EmptyExport_ReturnsEmptyStateWithoutShowLookups()
    {
        using var temp = new TempDirectory();
        var runner = ExportOnlyRunner("""{"Sources":[{"Packages":[],"SourceDetails":{"Name":"winget"}}]}""");
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Items);
        Assert.Equal("winget", result.Value!.ToolId);
        Assert.Single(runner.Requests);
    }

    [Fact]
    public async Task GetInventory_BoundsConcurrentShowLookups()
    {
        using var temp = new TempDirectory();
        const string exportJson = """
            {
              "Sources": [
                {
                  "Packages": [
                    { "PackageIdentifier": "Pkg.A", "Version": "1.0" },
                    { "PackageIdentifier": "Pkg.B", "Version": "1.0" },
                    { "PackageIdentifier": "Pkg.C", "Version": "1.0" },
                    { "PackageIdentifier": "Pkg.D", "Version": "1.0" },
                    { "PackageIdentifier": "Pkg.E", "Version": "1.0" },
                    { "PackageIdentifier": "Pkg.F", "Version": "1.0" }
                  ],
                  "SourceDetails": { "Name": "winget" }
                }
              ]
            }
            """;

        int current = 0;
        int maxObserved = 0;
        var runner = new FakeProcessRunner(async (request, cancellationToken) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, exportJson);
                return WingetFake.Exit(0);
            }

            int now = Interlocked.Increment(ref current);
            while (true)
            {
                int snapshot = Volatile.Read(ref maxObserved);
                if (now <= snapshot || Interlocked.CompareExchange(ref maxObserved, now, snapshot) == snapshot)
                {
                    break;
                }
            }

            try
            {
                await Task.Delay(40, cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref current);
            }

            string id = WingetFake.GetArgumentValue(request, "--id")!;
            return WingetFake.Exit(0, $"Found {id} [{id}]\r\nVersion: 2.0\r\n");
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { MaxDegreeOfParallelism = 2 });

        Assert.True(result.IsSuccess);
        Assert.Equal(6, result.Value!.Items.Count);
        Assert.Equal(2, maxObserved);
        Assert.All(result.Value!.Items, item =>
        {
            Assert.Equal("2.0", item.AvailableVersion!.Raw);
            Assert.Equal(item.Id, item.Name);
        });
    }

    [Fact]
    public async Task GetInventory_PreCancelledToken_ThrowsWithoutRunningWinget()
    {
        using var temp = new TempDirectory();
        var runner = ExportOnlyRunner(ExportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tool.GetInventoryAsync(cancellationToken: cts.Token));
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task GetInventory_CancelledDuringShowLookups_ThrowsOperationCanceled()
    {
        using var temp = new TempDirectory();
        var showStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new FakeProcessRunner(async (request, cancellationToken) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, ExportJson);
                return WingetFake.Exit(0);
            }

            showStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }

            return new ProcessRunResult { Started = true, Cancelled = true };
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });
        using var cts = new CancellationTokenSource();

        Task<OperationResult<SoftwareState>> task = tool.GetInventoryAsync(cancellationToken: cts.Token);
        await showStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    // ---------------------------------------------------------------- install / uninstall / upgrade

    [Fact]
    public async Task Install_WithVersionAndSource_SendsExpectedArguments()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner);
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.InstallAsync(
            new SoftwarePackageRequest
            {
                Id = "Git.Git",
                Version = SoftwareVersion.Parse("2.47.1"),
                Source = "winget",
            },
            progress);

        Assert.True(result.IsSuccess);
        SoftwareOperationResult value = result.Value!;
        Assert.Equal("Git.Git", value.PackageId);
        Assert.Equal(SoftwareOperationKind.Install, value.Operation);
        Assert.Equal(0, value.ExitCode);
        Assert.Null(value.Message);

        ProcessRunRequest request = Assert.Single(runner.Requests);
        Assert.Equal("winget", request.FileName);
        Assert.Equal(
            new[]
            {
                "install", "--id", "Git.Git", "--exact", "--version", "2.47.1", "--source", "winget",
                "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
            },
            request.Arguments);
        Assert.Equal(TimeSpan.FromMinutes(30), request.Timeout);
        Assert.Contains(progress.Values, item => item.Message.Contains("install", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Git.Git", progress.Values[0].PackageId);
    }

    [Fact]
    public async Task Install_MinimalRequest_UsesSaneDefaults()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "7zip.7zip" });

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[]
            {
                "install", "--id", "7zip.7zip", "--exact", "--silent",
                "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
            },
            Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Install_UnknownVersion_DoesNotPassVersionArgument()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(
            new SoftwarePackageRequest { Id = "7zip.7zip", Version = SoftwareVersion.Unknown });

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain("--version", Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Install_RespectsOptions()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var options = new WingetOptions
        {
            Executable = @"C:\tools\winget.exe",
            Silent = false,
            AcceptAgreements = false,
            DisableInteractivity = false,
            Scope = "machine",
        };
        var tool = new WingetSoftwareTool(runner, options);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "Vendor.App" });

        Assert.True(result.IsSuccess);
        ProcessRunRequest request = Assert.Single(runner.Requests);
        Assert.Equal(@"C:\tools\winget.exe", request.FileName);
        Assert.Equal(
            new[] { "install", "--id", "Vendor.App", "--exact", "--scope", "machine" },
            request.Arguments);
    }

    [Theory]
    [InlineData(-1978335212, OperationErrorCode.NotFound, "No packages found")]
    [InlineData(-1978335207, OperationErrorCode.PermissionDenied, "Command requires administrator privileges to run")]
    [InlineData(-1978335210, OperationErrorCode.AmbiguousMatch, "Multiple packages found matching the criteria")]
    [InlineData(-1978335230, OperationErrorCode.InvalidRequest, "Invalid command line arguments")]
    [InlineData(-1978335227, OperationErrorCode.Cancelled, "Cancellation signal received")]
    [InlineData(-1978335135, OperationErrorCode.AlreadyInstalled, "Found at least one version of the package installed.")]
    public async Task Install_NonZeroExit_MapsWingetExitCode(
        int exitCode,
        OperationErrorCode expectedCode,
        string expectedMessage)
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(exitCode, stderr: "winget diagnostics"));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" });

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(expectedCode, result.Error!.Code);
        Assert.Equal(expectedMessage, result.Error.Message);
        Assert.Contains(exitCode.ToString(CultureInfo.InvariantCulture), result.Error.Detail);
        Assert.Contains("winget diagnostics", result.Error.Detail);
    }

    [Fact]
    public async Task Install_UnknownExitCode_UsesFallbackDescription()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(4242));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ToolFailure, result.Error!.Code);
        Assert.Contains("4242", result.Error.Message);
        Assert.Contains("4242", result.Error.Detail);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Install_BlankId_ReturnsInvalidRequestWithoutRunningProcess(string id)
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = id });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidRequest, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Install_ProcessStartFailure_ReturnsToolUnavailable()
    {
        var runner = FakeProcessRunner.FromResult(_ => new ProcessRunResult
        {
            Started = false,
            StartFailureMessage = "The system cannot find the file specified.",
        });
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ToolUnavailable, result.Error!.Code);
        Assert.Contains("Could not start 'winget'", result.Error.Message);
        Assert.Contains("The system cannot find the file specified.", result.Error.Message);
    }

    [Fact]
    public async Task Install_Timeout_ReturnsTimeoutFailure()
    {
        var runner = FakeProcessRunner.FromResult(_ => new ProcessRunResult { Started = true, TimedOut = true });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { OperationTimeout = TimeSpan.FromSeconds(5) });

        var result = await tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.Timeout, result.Error!.Code);
        Assert.Contains("did not complete", result.Error.Message);
    }

    [Fact]
    public async Task Install_CancelledProcessOutcome_ThrowsOperationCanceled()
    {
        var runner = FakeProcessRunner.FromResult(_ => new ProcessRunResult { Started = true, Cancelled = true });
        var tool = new WingetSoftwareTool(runner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" }));
    }

    [Fact]
    public async Task Install_PreCancelledToken_ThrowsWithoutRunningProcess()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tool.InstallAsync(new SoftwarePackageRequest { Id = "Git.Git" }, cancellationToken: cts.Token));
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Uninstall_UsesExpectedArguments()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { Scope = "machine" });

        var result = await tool.UninstallAsync(
            new SoftwarePackageRequest { Id = "Git.Git", Version = SoftwareVersion.Parse("2.47.1"), Source = "winget" });

        Assert.True(result.IsSuccess);
        Assert.Equal(SoftwareOperationKind.Uninstall, result.Value!.Operation);
        Assert.Equal(
            new[]
            {
                "uninstall", "--id", "Git.Git", "--exact", "--version", "2.47.1", "--source", "winget",
                "--silent", "--accept-source-agreements", "--disable-interactivity",
            },
            Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Upgrade_UsesExpectedArguments()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { Scope = "machine" });

        var result = await tool.UpgradeAsync(
            new SoftwarePackageRequest { Id = "Git.Git", Version = SoftwareVersion.Parse("2.48.0"), Source = "winget" });

        Assert.True(result.IsSuccess);
        Assert.Equal(SoftwareOperationKind.Upgrade, result.Value!.Operation);
        Assert.Equal(0, result.Value!.ExitCode);
        Assert.Equal(
            new[]
            {
                "upgrade", "--id", "Git.Git", "--exact", "--version", "2.48.0", "--source", "winget",
                "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
                "--scope", "machine",
            },
            Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Upgrade_NonZeroExit_ReturnsMappedFailure()
    {
        var runner = FakeProcessRunner.FromResult(_ =>
            WingetFake.Exit(-1978335189, stderr: "No applicable update found."));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.UpgradeAsync(new SoftwarePackageRequest { Id = "Git.Git" });

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ToolFailure, result.Error!.Code);
        Assert.Equal("No applicable update found", result.Error.Message);
    }

    // ---------------------------------------------------------------- export manifest

    [Fact]
    public async Task ExportManifest_MapsPackagesAndDropsUnknownVersions()
    {
        using var temp = new TempDirectory();
        const string exportJson = """
            {
              "Sources": [
                {
                  "Packages": [
                    { "PackageIdentifier": "Git.Git", "Version": "2.47.1" },
                    { "PackageIdentifier": "Some.Package", "Version": "Unknown" },
                    { "PackageIdentifier": "No.Version" }
                  ],
                  "SourceDetails": { "Name": "winget" }
                },
                {
                  "Packages": [
                    { "PackageIdentifier": "Store.App", "Version": "1.0.0" }
                  ],
                  "SourceDetails": { "Name": "msstore" }
                }
              ]
            }
            """;
        var runner = ExportOnlyRunner(exportJson);
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.ExportManifestAsync();

        Assert.True(result.IsSuccess);
        PackageManifest manifest = result.Value!;
        Assert.Equal("winget-export", manifest.Name);
        Assert.Equal(1, manifest.SchemaVersion);
        Assert.Equal(4, manifest.Packages.Count);

        PackageRequirement git = manifest.Packages[0];
        Assert.Equal("Git.Git", git.Id);
        Assert.Equal("2.47.1", git.Version!.Raw);
        Assert.Equal("winget", git.Source);

        Assert.Equal("Some.Package", manifest.Packages[1].Id);
        Assert.Null(manifest.Packages[1].Version);
        Assert.Equal("winget", manifest.Packages[1].Source);

        Assert.Equal("No.Version", manifest.Packages[2].Id);
        Assert.Null(manifest.Packages[2].Version);

        Assert.Equal("Store.App", manifest.Packages[3].Id);
        Assert.Equal("1.0.0", manifest.Packages[3].Version!.Raw);
        Assert.Equal("msstore", manifest.Packages[3].Source);

        Assert.Single(runner.Requests);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public async Task ExportManifest_WhenExportFails_PropagatesError()
    {
        using var temp = new TempDirectory();
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(-1978335212));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.ExportManifestAsync();

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.NotFound, result.Error!.Code);
    }

    // ---------------------------------------------------------------- import manifest

    [Fact]
    public async Task ImportManifest_WritesWingetSchemaAndExecutesImport()
    {
        using var temp = new TempDirectory();
        string? capturedPath = null;
        string? capturedJson = null;
        var runner = new FakeProcessRunner((request, _) =>
        {
            if (!WingetFake.IsVerb(request, "import"))
            {
                throw new InvalidOperationException("Expected the import verb.");
            }

            capturedPath = WingetFake.GetArgumentValue(request, "--import-file");
            capturedJson = File.ReadAllText(capturedPath!);
            return Task.FromResult(WingetFake.Exit(0));
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });
        var manifest = new PackageManifest
        {
            Name = "desired",
            Packages =
            [
                new PackageRequirement { Id = "Git.Git", Version = SoftwareVersion.Parse("2.47.1") },
                new PackageRequirement { Id = "7zip.7zip", Source = "winget" },
                new PackageRequirement { Id = "Store.App", Source = "msstore" },
            ],
        };

        var result = await tool.ImportManifestAsync(manifest);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        ProcessRunRequest request = Assert.Single(runner.Requests);
        Assert.Equal(
            new[]
            {
                "import", "--import-file", capturedPath!, "--accept-package-agreements",
                "--accept-source-agreements", "--disable-interactivity",
            },
            request.Arguments);
        Assert.StartsWith(temp.Path, capturedPath!);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));

        using var document = JsonDocument.Parse(capturedJson!);
        JsonElement root = document.RootElement;
        Assert.Equal("https://aka.ms/winget-packages.schema.2.0.json", root.GetProperty("$schema").GetString());
        Assert.True(root.TryGetProperty("CreationDate", out _));

        List<JsonElement> sources = root.GetProperty("Sources").EnumerateArray().ToList();
        Assert.Equal(2, sources.Count);

        JsonElement wingetSource = Assert.Single(
            sources,
            source => source.GetProperty("SourceDetails").GetProperty("Name").GetString() == "winget");
        JsonElement wingetDetails = wingetSource.GetProperty("SourceDetails");
        Assert.Equal("https://cdn.winget.microsoft.com/cache", wingetDetails.GetProperty("Argument").GetString());
        Assert.Equal("Microsoft.Winget.Source_8wekyb3d8bbwe", wingetDetails.GetProperty("Identifier").GetString());
        Assert.Equal("Microsoft.PreIndexed.Package", wingetDetails.GetProperty("Type").GetString());

        List<JsonElement> wingetPackages = wingetSource.GetProperty("Packages").EnumerateArray().ToList();
        Assert.Equal(2, wingetPackages.Count);
        Assert.Equal("Git.Git", wingetPackages[0].GetProperty("PackageIdentifier").GetString());
        Assert.Equal("2.47.1", wingetPackages[0].GetProperty("Version").GetString());
        Assert.Equal("7zip.7zip", wingetPackages[1].GetProperty("PackageIdentifier").GetString());
        Assert.False(wingetPackages[1].TryGetProperty("Version", out _));

        JsonElement storeSource = Assert.Single(
            sources,
            source => source.GetProperty("SourceDetails").GetProperty("Name").GetString() == "msstore");
        JsonElement storePackage = Assert.Single(storeSource.GetProperty("Packages").EnumerateArray());
        Assert.Equal("Store.App", storePackage.GetProperty("PackageIdentifier").GetString());
    }

    [Fact]
    public async Task ImportManifest_Empty_ReturnsSuccessWithoutRunningWinget()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.ImportManifestAsync(new PackageManifest(), progress);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Empty(runner.Requests);
        Assert.NotEmpty(progress.Values);
    }

    [Fact]
    public async Task ImportManifest_BlankPackageId_ReturnsInvalidRequestWithoutRunningWinget()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        var manifest = new PackageManifest
        {
            Packages =
            [
                new PackageRequirement { Id = "Git.Git" },
                new PackageRequirement { Id = "   " },
            ],
        };

        var result = await tool.ImportManifestAsync(manifest);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidRequest, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task ImportManifest_NonZeroExit_ReturnsMappedFailureAndCleansTempFile()
    {
        using var temp = new TempDirectory();
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(-1978335180, stderr: "One or more packages failed."));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });
        var manifest = new PackageManifest
        {
            Packages = [new PackageRequirement { Id = "Git.Git" }],
        };

        var result = await tool.ImportManifestAsync(manifest);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ToolFailure, result.Error!.Code);
        Assert.Equal("Failed to install one or more imported packages", result.Error.Message);
        Assert.Contains("One or more packages failed.", result.Error.Detail);
        Assert.Single(runner.Requests);
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    // ---------------------------------------------------------------- catalog search

    private const string SearchTable = """
        Name                Id                      Version   Match        Source
        --------------------------------------------------------------------------------
        Git                 Git.Git                 2.48.0                 winget
        GitHub CLI          GitHub.cli              2.63.2    Tag: github  winget
        """;

    [Fact]
    public async Task Search_WithQueryAndSource_SendsExpectedArgumentsAndParsesResults()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0, SearchTable));
        var tool = new WingetSoftwareTool(runner, new WingetOptions { QueryTimeout = TimeSpan.FromSeconds(42) });
        var progress = new CollectingProgress<ToolProgress>();

        var result = await tool.SearchAsync("Git", "winget", progress);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Collection(
            result.Value!,
            first =>
            {
                Assert.Equal("Git.Git", first.Id);
                Assert.Equal("Git", first.Name);
                Assert.Equal("2.48.0", first.Version.Raw);
                Assert.Equal("winget", first.Source);
            },
            second =>
            {
                Assert.Equal("GitHub.cli", second.Id);
                Assert.Equal("2.63.2", second.Version.Raw);
            });

        ProcessRunRequest request = Assert.Single(runner.Requests);
        Assert.Equal("winget", request.FileName);
        Assert.Equal(
            new[] { "search", "Git", "--source", "winget", "--accept-source-agreements", "--disable-interactivity" },
            request.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(42), request.Timeout);

        Assert.Contains(progress.Values, item => item.Message.Contains("Searching the catalog for 'Git'", StringComparison.Ordinal));
        Assert.Equal(2, progress.Values.Max(item => item.Completed ?? 0));
    }

    [Fact]
    public async Task Search_WithoutSource_OmitsSourceArgument()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0, SearchTable));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.SearchAsync("  Git  ");

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "search", "Git", "--accept-source-agreements", "--disable-interactivity" },
            Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Search_RespectsAgreementAndInteractivityOptions()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0, SearchTable));
        var options = new WingetOptions { AcceptAgreements = false, DisableInteractivity = false };
        var tool = new WingetSoftwareTool(runner, options);

        var result = await tool.SearchAsync("git");

        Assert.True(result.IsSuccess);
        Assert.Equal(new[] { "search", "git" }, Assert.Single(runner.Requests).Arguments);
    }

    [Fact]
    public async Task Search_NoMatchesExitCode_ReturnsSuccessfulEmptyList()
    {
        var runner = FakeProcessRunner.FromResult(_ =>
            WingetFake.Exit(-1978335212, stderr: "No package found matching input criteria."));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.SearchAsync("zzzzzz");

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Empty(result.Value!);
        Assert.Single(runner.Requests);
    }

    [Fact]
    public async Task Search_OtherNonZeroExit_MapsFailure()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(-1978335207, stderr: "requires administrator"));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.SearchAsync("git");

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(OperationErrorCode.PermissionDenied, result.Error!.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Search_BlankQuery_ReturnsInvalidRequestWithoutRunningProcess(string query)
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.SearchAsync(query);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidRequest, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Search_PreCancelledToken_ThrowsWithoutRunningProcess()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => tool.SearchAsync("git", cancellationToken: cts.Token));
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task Search_CancelledProcessOutcome_ThrowsOperationCanceled()
    {
        var runner = FakeProcessRunner.FromResult(_ => new ProcessRunResult { Started = true, Cancelled = true });
        var tool = new WingetSoftwareTool(runner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tool.SearchAsync("git"));
    }

    [Fact]
    public async Task Search_ProcessStartFailure_ReturnsToolUnavailable()
    {
        var runner = FakeProcessRunner.FromResult(_ => new ProcessRunResult { Started = false, StartFailureMessage = "nope" });
        var tool = new WingetSoftwareTool(runner);

        var result = await tool.SearchAsync("git");

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.ToolUnavailable, result.Error!.Code);
    }

    [Fact]
    public void Descriptor_ExposesCatalogCapability()
    {
        var tool = new WingetSoftwareTool(FakeProcessRunner.FromResult(_ => WingetFake.Exit(0)));

        Assert.IsAssignableFrom<ISoftwareCatalog>(tool);
        Assert.Equal("winget", tool.Descriptor.Id);
    }

    // ---------------------------------------------------------------- general tool surface

    [Fact]
    public async Task ExecuteAsync_SoftwareInstall_DispatchesToInstall()
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner);
        var request = new OperationRequest
        {
            ToolId = "winget",
            Operation = SoftwareOperations.Install,
            Arguments = new Dictionary<string, string>
            {
                [SoftwareOperations.IdArgument] = "Git.Git",
                [SoftwareOperations.VersionArgument] = "2.47.1",
                [SoftwareOperations.SourceArgument] = "winget",
            },
        };

        var result = await tool.ExecuteAsync(request);

        Assert.True(result.IsSuccess);
        ToolOperationResult value = result.Value!;
        Assert.Equal("winget", value.ToolId);
        Assert.Equal(SoftwareOperations.Install, value.Operation);
        Assert.Equal("Git.Git", value.Output["packageId"]);
        Assert.Equal("Install", value.Output["operation"]);
        Assert.Equal("0", value.Output["exitCode"]);
        Assert.Equal(
            new[]
            {
                "install", "--id", "Git.Git", "--exact", "--version", "2.47.1", "--source", "winget",
                "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
            },
            Assert.Single(runner.Requests).Arguments);
    }

    [Theory]
    [InlineData(SoftwareOperations.Uninstall, "uninstall")]
    [InlineData(SoftwareOperations.Upgrade, "upgrade")]
    public async Task ExecuteAsync_SoftwareUninstallAndUpgrade_DispatchToTypedOperations(
        string operation,
        string expectedVerb)
    {
        var runner = FakeProcessRunner.FromResult(_ => WingetFake.Exit(0));
        var tool = new WingetSoftwareTool(runner);
        var request = new OperationRequest
        {
            ToolId = "winget",
            Operation = operation,
            Arguments = new Dictionary<string, string> { [SoftwareOperations.IdArgument] = "Git.Git" },
        };

        var result = await tool.ExecuteAsync(request);

        Assert.True(result.IsSuccess);
        Assert.Equal(operation, result.Value!.Operation);
        ProcessRunRequest processRequest = Assert.Single(runner.Requests);
        Assert.Equal(expectedVerb, processRequest.Arguments[0]);
        Assert.Equal("--id", processRequest.Arguments[1]);
        Assert.Equal("Git.Git", processRequest.Arguments[2]);
    }

    [Fact]
    public async Task ExecuteAsync_UnsupportedOperation_ReturnsNotSupported()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        var request = new OperationRequest { ToolId = "winget", Operation = "device.tap" };

        var result = await tool.ExecuteAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.NotSupported, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task ExecuteAsync_ForeignToolId_ReturnsInvalidRequest()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        var request = new OperationRequest { ToolId = "teledroid", Operation = SoftwareOperations.Install };

        var result = await tool.ExecuteAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidRequest, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    [Fact]
    public async Task ExecuteAsync_BlankPackageId_ReturnsInvalidRequest()
    {
        var runner = FakeProcessRunner.FromResult(_ => throw new InvalidOperationException("Process must not run."));
        var tool = new WingetSoftwareTool(runner);
        var request = new OperationRequest
        {
            ToolId = "winget",
            Operation = SoftwareOperations.Install,
            Arguments = new Dictionary<string, string>(),
        };

        var result = await tool.ExecuteAsync(request);

        Assert.False(result.IsSuccess);
        Assert.Equal(OperationErrorCode.InvalidRequest, result.Error!.Code);
        Assert.Empty(runner.Requests);
    }

    private const string MultiSourceExportJson = """
        {
          "Sources": [
            {
              "Packages": [
                { "PackageIdentifier": "Git.Git", "Version": "2.47.1" },
                { "PackageIdentifier": "7zip.7zip", "Version": "24.09" }
              ],
              "SourceDetails": { "Name": "winget" }
            },
            {
              "Packages": [
                { "PackageIdentifier": "Store.App", "Version": "1.0.0" }
              ],
              "SourceDetails": { "Name": "msstore" }
            },
            {
              "Packages": [
                { "PackageIdentifier": "Other.App", "Version": "9.9" }
              ],
              "SourceDetails": { "Name": "contoso" }
            }
          ]
        }
        """;

    private static FakeProcessRunner MultiSourceRunner(string exportJson)
        => new((request, _) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, exportJson);
                return Task.FromResult(WingetFake.Exit(0));
            }

            if (WingetFake.IsVerb(request, "show"))
            {
                string id = WingetFake.GetArgumentValue(request, "--id")!;
                return Task.FromResult(WingetFake.Exit(0, $"Found {id} [{id}]\r\nVersion: 2.0\r\n"));
            }

            throw new InvalidOperationException($"Unexpected winget invocation: {string.Join(' ', request.Arguments)}");
        });

    private static FakeProcessRunner ExportOnlyRunner(string exportJson)
        => new((request, _) =>
        {
            if (!WingetFake.IsVerb(request, "export"))
            {
                throw new InvalidOperationException($"Unexpected winget invocation: {string.Join(' ', request.Arguments)}");
            }

            string output = WingetFake.GetArgumentValue(request, "--output")!;
            File.WriteAllText(output, exportJson);
            return Task.FromResult(WingetFake.Exit(0));
        });
}
