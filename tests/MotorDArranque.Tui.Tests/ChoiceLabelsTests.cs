using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Menus;

namespace MotorDArranque.Tui.Tests;

/// <summary>
/// Covers the prompt labels: the installed row is identified by the program name (the id is a fallback for
/// export-only items that carry no name), and every dynamic value stays literal under Spectre markup.
/// </summary>
public class ChoiceLabelsTests
{
    private static SoftwareItem Item(
        string id,
        string name = "",
        string? installed = "1.0",
        string? available = null)
        => new()
        {
            Id = id,
            Name = name,
            InstalledVersion = installed is null ? null : SoftwareVersion.Parse(installed),
            AvailableVersion = available is null ? null : SoftwareVersion.Parse(available),
            Source = "winget",
        };

    [Fact]
    public void Installed_ShowsTheProgramName_AndNotTheId()
    {
        string label = ChoiceLabels.Installed(Item("Git.Git", "Git"));

        Assert.Contains("Git", label);
        Assert.DoesNotContain("Git.Git", label);
    }

    [Fact]
    public void Installed_FallsBackToTheId_WhenNoNameIsKnown()
    {
        string blank = ChoiceLabels.Installed(Item("7zip.7zip", name: ""));
        string whitespace = ChoiceLabels.Installed(Item("7zip.7zip", name: "   "));

        Assert.Contains("7zip.7zip", blank);
        Assert.Contains("7zip.7zip", whitespace);
        Assert.StartsWith("7zip.7zip", blank, StringComparison.Ordinal);
    }

    [Fact]
    public void Installed_EscapesMarkupCharactersInTheName()
    {
        string label = ChoiceLabels.Installed(Item("Evil.[red]Id", "Evil[red]Name[/]"));

        // The label is Spectre markup, so escaping doubles every bracket: "[red]" must arrive as "[[red]]".
        Assert.Contains("Evil[[red]]Name[[/]]", label);
        Assert.DoesNotContain("Evil.[red]Id", label);
    }

    [Fact]
    public void Installed_KeepsTheInstalledVersionAndTheYellowUpdateArrow()
    {
        string label = ChoiceLabels.Installed(Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0"));

        Assert.Contains("[yellow]2.47.1 → 2.48.0[/]", label);
    }

    [Fact]
    public void Installed_ShowsTheGreyInstalledVersion_WhenNoUpdateExists()
    {
        string label = ChoiceLabels.Installed(Item("Git.Git", "Git", installed: "2.47.1"));

        Assert.Contains("[grey]2.47.1[/]", label);
        Assert.DoesNotContain("→", label, StringComparison.Ordinal);
    }

    [Fact]
    public void SearchResult_KeepsTheNameAndTheId()
    {
        var result = new SoftwareSearchResult
        {
            Id = "Git.Git",
            Name = "Git",
            Version = SoftwareVersion.Parse("2.48.0"),
            Source = "winget",
        };

        string label = ChoiceLabels.SearchResult(result);

        Assert.Contains("Git", label);
        Assert.Contains("Git.Git", label);
        Assert.Contains("2.48.0", label);
    }

    [Fact]
    public void QueueEntry_ShowsTheIdAndLatestVersion_WhenNoVersionIsPinned()
    {
        string label = ChoiceLabels.QueueEntry(new PackageRequirement { Id = "Git.Git", Source = "winget" });

        Assert.Contains("Git.Git", label);
        Assert.Contains("última", label);
        Assert.Contains("winget", label);
    }

    [Fact]
    public void QueueEntry_EscapesMarkupCharactersInTheId_AndShowsAPinnedVersion()
    {
        string label = ChoiceLabels.QueueEntry(new PackageRequirement
        {
            Id = "Evil.[red]Id",
            Version = SoftwareVersion.Parse("2.48.0"),
        });

        Assert.Contains("Evil.[[red]]Id", label);
        Assert.Contains("2.48.0", label);
    }
}
