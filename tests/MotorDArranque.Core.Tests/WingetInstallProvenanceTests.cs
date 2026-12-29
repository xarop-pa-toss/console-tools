using System.Text.Json;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tests.TestSupport;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Core.Tests;

public class WingetInstallProvenanceTests
{
    private static SoftwareItem Item(string id, string source = "winget", bool installed = true) => new()
    {
        Id = id,
        InstalledVersion = installed ? SoftwareVersion.Parse("1.0") : null,
        Source = source,
    };

    private sealed class FakeMarkerSource(params WingetInstallMarker[] markers) : IWingetInstallMarkerSource
    {
        public int ReadCount { get; private set; }

        public IReadOnlyList<WingetInstallMarker> ReadMarkers()
        {
            ReadCount++;
            return markers;
        }
    }

    // ---------------------------------------------------------------- source rule

    [Theory]
    [InlineData("msstore")]
    [InlineData("MSStore")]
    [InlineData("  msstore  ")]
    public void Apply_MicrosoftStoreSource_IsProvenInstalledWithoutAnyMarker(string source)
    {
        SoftwareItem result = WingetInstallProvenance.Apply(Item("Store.App", source), []);

        Assert.True(result.InstalledByWingetOrStore);
    }

    [Fact]
    public void Apply_WingetSourceWithoutAMarker_IsNotProven()
    {
        // The crux: "winget" only means the id matches a catalog package, not that winget installed it.
        SoftwareItem result = WingetInstallProvenance.Apply(Item("Git.Git", "winget"), []);

        Assert.False(result.InstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- WinGetPackageIdentifier

    [Theory]
    [InlineData("Git.Git")]
    [InlineData("git.git")]
    [InlineData("GIT.GIT")]
    public void Apply_PackageIdentifierMarker_MatchesIdCaseInsensitively(string markerId)
    {
        WingetInstallMarker marker = new() { PackageIdentifier = markerId };

        SoftwareItem result = WingetInstallProvenance.Apply(Item("Git.Git"), [marker]);

        Assert.True(result.InstalledByWingetOrStore);
    }

    [Fact]
    public void Apply_PackageIdentifierMarker_WithSurroundingWhitespace_StillMatches()
    {
        WingetInstallMarker marker = new() { PackageIdentifier = "  Git.Git  " };

        Assert.True(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    [Fact]
    public void Apply_PackageIdentifierMarkerForAnotherPackage_DoesNotMatch()
    {
        WingetInstallMarker marker = new() { PackageIdentifier = "7zip.7zip" };

        Assert.False(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- InstallSource \WinGet\<id>.<version>

    [Theory]
    [InlineData(@"C:\Users\me\AppData\Local\Temp\WinGet\Git.Git.2.47.1\")]
    [InlineData(@"C:\Users\me\AppData\Local\Temp\WinGet\Git.Git.2.47.1")]
    [InlineData(@"C:\Users\me\AppData\Local\Temp\WinGet\Git.Git.2.47.1\Git-2.47.1.exe")]
    [InlineData(@"C:\Temp\winget\git.git.2.47.1\")]
    [InlineData(@"C:\Temp\WinGet\Git.Git\")]
    public void Apply_InstallSourceUnderWinGetDirectory_MatchesIdOrIdDotVersion(string installSource)
    {
        WingetInstallMarker marker = new() { InstallSource = installSource };

        Assert.True(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    [Theory]
    [InlineData(@"C:\Temp\WinGet\Git.GitHub.1.0\")]
    [InlineData(@"C:\Temp\WinGet\Git.Git-Extra.1.0\")]
    [InlineData(@"C:\Temp\WinGet\Other.App.1.0\")]
    [InlineData(@"C:\Temp\WinGet\")]
    [InlineData(@"C:\Program Files\Git\")]
    [InlineData(@"C:\Temp\WinGetOther\Git.Git.1.0\")]
    [InlineData("")]
    public void Apply_UnrelatedOrNonWingetInstallSource_DoesNotMatch(string installSource)
    {
        WingetInstallMarker marker = new() { InstallSource = installSource };

        Assert.False(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- UninstallString

    [Theory]
    [InlineData("winget uninstall --id Git.Git")]
    [InlineData("winget.exe uninstall --id git.git --source winget")]
    [InlineData(@"C:\Program Files\WindowsApps\winget.exe uninstall ""Git.Git""")]
    [InlineData("WINGET UNINSTALL --id=Git.Git")]
    public void Apply_WingetUninstallStringForTheSameId_Matches(string uninstallString)
    {
        WingetInstallMarker marker = new() { UninstallString = uninstallString };

        Assert.True(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    [Theory]
    [InlineData("winget uninstall --id Git.GitHub")]
    [InlineData("winget uninstall --id Other.App")]
    [InlineData(@"C:\Program Files\Git\uninstall.exe")]
    [InlineData("MsiExec.exe /X{Git.Git}")]
    [InlineData("")]
    public void Apply_UninstallStringNotTargetingThisId_DoesNotMatch(string uninstallString)
    {
        WingetInstallMarker marker = new() { UninstallString = uninstallString };

        Assert.False(WingetInstallProvenance.Apply(Item("Git.Git"), [marker]).InstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- collection / snapshot helpers

    [Fact]
    public void Apply_Collection_StampsOnlyTheMatchingItems_AndKeepsInputUnchanged()
    {
        IReadOnlyList<SoftwareItem> items =
        [
            Item("Git.Git"),
            Item("7zip.7zip"),
            Item("Store.App", "msstore"),
        ];
        WingetInstallMarker[] markers = [new() { PackageIdentifier = "Git.Git" }];

        IReadOnlyList<SoftwareItem> applied = WingetInstallProvenance.Apply(items, markers);

        Assert.Equal(new[] { true, false, true }, applied.Select(item => item.InstalledByWingetOrStore));
        Assert.All(items, item => Assert.False(item.InstalledByWingetOrStore));
    }

    [Fact]
    public void Refresh_RecomputesProvenanceForASnapshot_FromStaleFlags()
    {
        var state = new SoftwareState
        {
            ToolId = "winget",
            Items =
            [
                Item("Git.Git") with { InstalledByWingetOrStore = false },
                Item("Old.Marker") with { InstalledByWingetOrStore = true },
                Item("Store.App", "msstore"),
            ],
        };
        WingetInstallMarker[] markers = [new() { PackageIdentifier = "Git.Git" }];

        SoftwareState refreshed = WingetInstallProvenance.Refresh(state, markers);

        Assert.Equal(new[] { true, false, true }, refreshed.Items.Select(item => item.InstalledByWingetOrStore));
        Assert.Equal("winget", refreshed.ToolId);
        Assert.False(state.Items[0].InstalledByWingetOrStore);
    }

    [Fact]
    public void SoftwareItem_InstalledByWingetOrStore_RoundTripsThroughJson_AndDefaultsToFalse()
    {
        SoftwareItem marked = Item("Git.Git") with { InstalledByWingetOrStore = true };

        string json = JsonSerializer.Serialize(marked);
        SoftwareItem? copy = JsonSerializer.Deserialize<SoftwareItem>(json);

        Assert.Contains("\"InstalledByWingetOrStore\":true", json);
        Assert.NotNull(copy);
        Assert.True(copy!.InstalledByWingetOrStore);

        // A snapshot written before the field existed deserializes with the safe default (not proven).
        const string legacyJson =
            """{"Id":"Git.Git","InstalledVersion":"1.0","Source":"winget"}""";
        SoftwareItem? legacy = JsonSerializer.Deserialize<SoftwareItem>(legacyJson);
        Assert.NotNull(legacy);
        Assert.False(legacy!.InstalledByWingetOrStore);
    }

    // ---------------------------------------------------------------- adapter integration

    [Fact]
    public async Task GetInventory_StampsProvenanceFromTheMarkerSource_WithOneScanAndNoExtraWingetCalls()
    {
        using var temp = new TempDirectory();
        const string exportJson = """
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
                }
              ]
            }
            """;
        var runner = new FakeProcessRunner((request, _) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, exportJson);
                return Task.FromResult(WingetFake.Exit(0));
            }

            string id = WingetFake.GetArgumentValue(request, "--id")!;
            return Task.FromResult(WingetFake.Exit(0, $"Found {id} [{id}]\r\nVersion: 2.0\r\n"));
        });
        var markers = new FakeMarkerSource(new WingetInstallMarker
        {
            InstallSource = @"C:\Temp\WinGet\Git.Git.2.47.1\",
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path }, markers);

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { MaxDegreeOfParallelism = 1 });

        Assert.True(result.IsSuccess);
        Assert.Equal(
            new[] { "Git.Git=True", "7zip.7zip=False", "Store.App=True" },
            result.Value!.Items.Select(item => $"{item.Id}={item.InstalledByWingetOrStore}"));
        Assert.Equal(1, markers.ReadCount);
        // Export + one show per package: provenance added no winget call.
        Assert.Equal(4, runner.Requests.Count);
    }

    [Fact]
    public async Task GetInventory_WithoutAMarkerSource_OnlyTheStoreSourceIsProven()
    {
        using var temp = new TempDirectory();
        const string exportJson = """
            {
              "Sources": [
                {
                  "Packages": [{ "PackageIdentifier": "Git.Git", "Version": "2.47.1" }],
                  "SourceDetails": { "Name": "winget" }
                },
                {
                  "Packages": [{ "PackageIdentifier": "Store.App", "Version": "1.0.0" }],
                  "SourceDetails": { "Name": "msstore" }
                }
              ]
            }
            """;
        var runner = new FakeProcessRunner((request, _) =>
        {
            if (WingetFake.IsVerb(request, "export"))
            {
                File.WriteAllText(WingetFake.GetArgumentValue(request, "--output")!, exportJson);
                return Task.FromResult(WingetFake.Exit(0));
            }

            string id = WingetFake.GetArgumentValue(request, "--id")!;
            return Task.FromResult(WingetFake.Exit(0, $"Found {id} [{id}]\r\nVersion: 2.0\r\n"));
        });
        var tool = new WingetSoftwareTool(runner, new WingetOptions { TempDirectory = temp.Path });

        var result = await tool.GetInventoryAsync(new SoftwareInventoryOptions { MaxDegreeOfParallelism = 1 });

        Assert.True(result.IsSuccess);
        Assert.False(Assert.Single(result.Value!.Items, item => item.Id == "Git.Git").InstalledByWingetOrStore);
        Assert.True(Assert.Single(result.Value!.Items, item => item.Id == "Store.App").InstalledByWingetOrStore);
    }

    [Fact]
    public void RegistryMarkerSource_OnWindows_ReadsWithoutThrowing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        IReadOnlyList<WingetInstallMarker> markers = new WindowsRegistryInstallMarkerSource().ReadMarkers();

        Assert.NotNull(markers);
    }
}
