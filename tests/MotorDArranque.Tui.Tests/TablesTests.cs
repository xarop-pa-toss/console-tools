using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Rendering;
using Spectre.Console;
using Spectre.Console.Testing;

namespace MotorDArranque.Tui.Tests;

public class TablesTests
{
    private static TestConsole CreateConsole()
    {
        var console = new TestConsole();
        console.Profile.Width = 400;
        return console;
    }

    private static SoftwareItem Item(
        string id,
        string name = "",
        string? installed = null,
        string? available = null,
        string source = "winget")
        => new()
        {
            Id = id,
            Name = name,
            InstalledVersion = installed is null ? null : SoftwareVersion.Parse(installed),
            AvailableVersion = available is null ? null : SoftwareVersion.Parse(available),
            Source = source,
        };

    [Fact]
    public void Inventory_RendersOneRowPerPackageWithHeaders()
    {
        var items = new[]
        {
            Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0"),
            Item("7zip.7zip", "7-Zip", installed: "24.09", available: "24.09"),
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.Contains("Programas instalados (2)", output);
        Assert.Contains("Nome", output);
        Assert.Contains("Id", output);
        Assert.Contains("Instalado", output);
        Assert.Contains("Disponível", output);
        Assert.Contains("Git.Git", output);
        Assert.Contains("2.47.1", output);
        Assert.Contains("2.48.0", output);
        Assert.Contains("1 com actualização disponível", output);
    }

    [Fact]
    public void Inventory_HasNoEstadoColumn_StateLivesInTheAvailableVersionColour()
    {
        var items = new[]
        {
            Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0"),
            Item("7zip.7zip", "7-Zip", installed: "24.09", available: "24.09"),
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.DoesNotContain("Estado", output);
        Assert.DoesNotContain("Actualização disponível", output);
        Assert.DoesNotContain("Actualizado", output);
        Assert.DoesNotContain("Por verificar", output);
        Assert.DoesNotContain("Não instalado", output);
    }

    [Fact]
    public void Inventory_ListsPackagesWithAnUpdateBeforeUpToDateOnes()
    {
        var items = new[]
        {
            Item("AAA.UpToDate", "AAA", installed: "1.0", available: "1.0"),
            Item("ZZZ.Outdated", "ZZZ", installed: "1.0", available: "2.0"),
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.True(
            output.IndexOf("ZZZ.Outdated", StringComparison.Ordinal) < output.IndexOf("AAA.UpToDate", StringComparison.Ordinal),
            "the package with an available update must be listed first");
    }

    [Fact]
    public void Inventory_EscapesMarkupCharactersInNamesAndIds()
    {
        var items = new[] { Item("Evil.[red]Id", "Evil[red]Name[/]", installed: "1.0", available: "[bold]2.0[/]") };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.Contains("Evil[red]Name[/]", output);
        Assert.Contains("Evil.[red]Id", output);
        Assert.Contains("[bold]2.0[/]", output);
    }

    [Fact]
    public void Inventory_UnresolvedAvailableVersion_RendersADashNeutrally_NeverAsUpToDate()
    {
        var items = new[] { Item("Unresolved.Pkg", "Unresolved", installed: "1.0") };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.Contains("Unresolved.Pkg", output);
        Assert.Contains("—", output);
        Assert.DoesNotContain("Por verificar", output);
        Assert.DoesNotContain("Actualização disponível", output);
    }

    [Fact]
    public void AvailableVersionStyle_UpdateAvailable_IsYellow()
    {
        Style style = Tables.AvailableVersionStyle(Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0"));

        Assert.Equal(Color.Yellow, style.Foreground);
    }

    [Fact]
    public void AvailableVersionStyle_InstalledAndCurrent_IsGreen()
    {
        Style style = Tables.AvailableVersionStyle(Item("7zip.7zip", "7-Zip", installed: "24.09", available: "24.09"));

        Assert.Equal(Color.Green, style.Foreground);
    }

    [Fact]
    public void AvailableVersionStyle_NotResolved_IsNeutralGrey_NotGreen()
    {
        Style style = Tables.AvailableVersionStyle(Item("Unresolved.Pkg", "Unresolved", installed: "1.0"));

        Assert.Equal(Color.Grey, style.Foreground);
        Assert.Equal("—", Tables.VersionText(Item("Unresolved.Pkg", installed: "1.0").AvailableVersion));
    }

    [Fact]
    public void AvailableVersionStyle_UnknownAvailableVersion_IsNeutralGrey_NotGreen()
    {
        // A lookup that reported "Unknown" tells us nothing about being up to date.
        Style style = Tables.AvailableVersionStyle(Item("Unknown.Pkg", "Unknown", installed: "1.0", available: "Unknown"));

        Assert.Equal(Color.Grey, style.Foreground);
    }

    [Fact]
    public void AvailableVersionStyle_NotInstalledPackage_IsNotColouredAsUpToDate()
    {
        // A package that is not installed is neither "update available" nor "up to date".
        Style style = Tables.AvailableVersionStyle(Item("NotInstalled.Pkg", "Not installed", available: "3.0"));

        Assert.Equal(Color.Grey, style.Foreground);
    }

    [Fact]
    public void Inventory_RendersTheAvailableVersionColoursInTheTable_NotJustInTheStyleHelper()
    {
        var items = new[]
        {
            Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0"),
            Item("7zip.7zip", "7-Zip", installed: "24.09", available: "24.09"),
            Item("Unresolved.Pkg", "Unresolved", installed: "1.0"),
        };
        var console = new TestConsole { EmitAnsiSequences = true };
        console.Profile.Width = 400;
        console.Profile.Capabilities.Unicode = true;

        console.Write(Tables.Inventory(items));

        // Spectre's 8-bit codes for the three states: yellow 11, green 2, grey 8.
        string output = console.Output;
        Assert.Contains("\u001b[38;5;11m2.48.0", output); // yellow: update available
        Assert.Contains("\u001b[38;5;2m24.09", output);    // green: installed and up to date
        Assert.Contains("\u001b[38;5;8m—", output);        // grey: nothing verified
    }

    [Fact]
    public void Inventory_UnknownInstalledVersionIsNamed()
    {
        var items = new[] { Item("UnknownVersion.Pkg", "Unknown version", installed: "Unknown") };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        Assert.Contains("Desconhecida", console.Output);
    }

    [Fact]
    public void Inventory_EmptyList_RendersWithoutThrowing()
    {
        TestConsole console = CreateConsole();

        Exception? thrown = Record.Exception(() => console.Write(Tables.Inventory([])));

        Assert.Null(thrown);
        Assert.Contains("Programas instalados (0)", console.Output);
        Assert.Contains("0 com actualização disponível", console.Output);
    }

    [Fact]
    public void Inventory_WithCaptionNote_ShowsTheNoteNextToTheUpdateCount()
    {
        // A wide table so the caption (update count + note) stays on one line: Spectre wraps a caption to the
        // table width, which is now narrower because the Estado column is gone.
        var items = new[]
        {
            Item(
                "Contoso.VeryLongPackageIdentifier",
                "Contoso Very Long Program Name",
                installed: "2.47.1",
                available: "2.48.0"),
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items, "filtro: só WinGet + Loja Microsoft"));

        string output = console.Output;
        Assert.Contains("1 com actualização disponível", output);
        Assert.Contains("filtro: só WinGet + Loja Microsoft", output);
    }

    [Fact]
    public void PackageDraft_RendersThePickedPackagesWithVersionAndSource()
    {
        var packages = new[]
        {
            new PackageRequirement { Id = "Git.Git", Version = SoftwareVersion.Parse("2.47.1"), Source = "winget" },
            new PackageRequirement { Id = "Store.App", Version = null, Source = "msstore" },
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.PackageDraft(packages));

        string output = console.Output;
        Assert.Contains("Pacote em construção (2)", output);
        Assert.Contains("Git.Git", output);
        Assert.Contains("2.47.1", output);
        Assert.Contains("msstore", output);
        Assert.Contains("—", output);
    }

    [Fact]
    public void PackageDraft_WithACustomTitle_UsesItWithTheCount()
    {
        var packages = new[] { new PackageRequirement { Id = "Git.Git", Source = "winget" } };
        TestConsole console = CreateConsole();

        console.Write(Tables.PackageDraft(packages, "Programas a instalar"));

        Assert.Contains("Programas a instalar (1)", console.Output);
    }

    [Fact]
    public void Timestamp_FormatsTheLocalTimeOfTheSnapshot()
    {
        TimeZoneInfo zone = TimeZoneInfo.Local;
        var instant = new DateTimeOffset(2026, 12, 28, 14, 30, 0, zone.GetUtcOffset(new DateTime(2026, 12, 28)));

        Assert.Equal("28-12-2026 14:30", Tables.Timestamp(instant));
    }

    [Fact]
    public void Outcomes_RendersSuccessAndFailureWithDetail()
    {
        var outcomes = new[]
        {
            new ItemOutcome { Id = "Git.Git", Succeeded = true, Detail = null },
            new ItemOutcome { Id = "Evil.[red]Pkg", Succeeded = false, Detail = "No packages found (exit -1978335212)" },
        };
        TestConsole console = CreateConsole();

        console.Write(Tables.Outcomes(outcomes));

        string output = console.Output;
        Assert.Contains("Resultado por pacote (1/2 com sucesso)", output);
        Assert.Contains("OK", output);
        Assert.Contains("Falhou", output);
        Assert.Contains("Evil.[red]Pkg", output);
        Assert.Contains("No packages found (exit -1978335212)", output);
    }
}
