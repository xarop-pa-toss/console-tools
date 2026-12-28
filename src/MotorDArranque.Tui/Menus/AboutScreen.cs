using System.Reflection;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Presentation;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// "Sobre": the real facts the app knows about itself — its version, the software tool it drives through
/// Core (descriptor as advertised to the controller) and the folders it writes to. Replaces the old entry
/// that printed "nothing".
/// </summary>
public sealed class AboutScreen(ISoftwareTool softwareTool)
{
    /// <summary>Renders the about table.</summary>
    public Task<UiResult> RunAsync(CancellationToken cancellationToken = default)
    {
        ToolDescriptor descriptor = softwareTool.Descriptor;

        var table = new Table()
            .Border(TableBorder.Rounded)
            .BorderColor(Color.Purple)
            .Title(new TableTitle("Sobre o Motor d'Arranque", Styles.Accent))
            .HideHeaders();

        table.AddColumn(new TableColumn("Campo"));
        table.AddColumn(new TableColumn("Valor"));

        table.AddRow(new Text("Aplicação"), new Text($"Motor d'Arranque {AppVersion()}"));
        table.AddRow(
            new Text("Ferramenta de software"),
            new Text($"{descriptor.DisplayName} ({descriptor.Id}) {descriptor.Version}"));
        table.AddRow(
            new Text("Capacidades"),
            new Text(descriptor.Capabilities.Count == 0 ? "—" : string.Join(", ", descriptor.Capabilities)));
        table.AddRow(new Text("Registos"), new Text(AppPaths.LogDirectory));
        table.AddRow(new Text("Manifestos"), new Text(AppPaths.ManifestsDirectory));

        AnsiConsole.WriteLine();
        AnsiConsole.Write(table);

        return Task.FromResult(new UiResult());
    }

    private static string AppVersion()
    {
        Version? version = Assembly.GetExecutingAssembly().GetName().Version;
        return version is null ? "desconhecida" : $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
