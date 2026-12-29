using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;
using MotorDArranque.Tui.Cancellation;
using Spectre.Console;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Runs one catalog search (<see cref="ISoftwareCatalog.SearchAsync"/>) under the shared live status: the
/// status text carries the cancel hint and the search runs inside an <see cref="OperationScope"/>, so
/// Ctrl+C or "q" cancels just that search.
/// </summary>
/// <remarks>
/// Shared by the install flow and the package builder so both show the same cancellable progress and map
/// cancellation the same way. Cancellation is thrown as <see cref="OperationCanceledException"/> (Core's
/// policy); each caller decides how to recover — the install flow keeps its queue, the builder keeps its
/// picks.
/// </remarks>
internal static class CatalogSearch
{
    /// <summary>Plain status text for a search of <paramref name="query"/> (no markup).</summary>
    internal static string StatusText(string query) => OperationCanceller.WithHint($"A procurar '{query.Trim()}' no catálogo...");

    /// <summary>Searches the catalog for <paramref name="query"/> with a cancellable status line.</summary>
    public static async Task<OperationResult<IReadOnlyList<SoftwareSearchResult>>> RunAsync(
        ISoftwareCatalog catalog,
        OperationCanceller canceller,
        string query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(canceller);

        string trimmed = query.Trim();
        string status = Markup.Escape(StatusText(trimmed));

        return await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync(status, async _ =>
            {
                await using OperationScope scope = canceller.Begin(cancellationToken);
                return await catalog.SearchAsync(
                    trimmed,
                    source: null,
                    progress: null,
                    cancellationToken: scope.Token);
            });
    }
}
