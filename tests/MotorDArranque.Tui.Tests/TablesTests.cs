using MotorDArranque.Core.Software;
using MotorDArranque.Tui.Presentation;
using MotorDArranque.Tui.Rendering;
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
        Assert.Contains("Estado", output);
        Assert.Contains("Git.Git", output);
        Assert.Contains("2.47.1", output);
        Assert.Contains("2.48.0", output);
        Assert.Contains("Actualização disponível", output);
        Assert.Contains("Actualizado", output);
        Assert.Contains("1 com actualização disponível", output);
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
    public void Inventory_UnresolvedVersionIsReportedAsNotChecked()
    {
        var items = new[] { Item("Unresolved.Pkg", "Unresolved", installed: "1.0") };
        TestConsole console = CreateConsole();

        console.Write(Tables.Inventory(items));

        string output = console.Output;
        Assert.Contains("Por verificar", output);
        Assert.DoesNotContain("Actualização disponível", output);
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
        var items = new[] { Item("Git.Git", "Git", installed: "2.47.1", available: "2.48.0") };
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
