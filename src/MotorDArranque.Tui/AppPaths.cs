namespace MotorDArranque.Tui;

/// <summary>
/// Filesystem locations the TUI writes to. Presentation-layer concern only: Core defines no paths.
/// Everything lives under the user's temp folder so the app needs no install step.
/// </summary>
internal static class AppPaths
{
    /// <summary>Root folder for TUI runtime state under the user's temp directory.</summary>
    public static readonly string AppDirectory = Path.Combine(Path.GetTempPath(), "MotorDArranque");

    /// <summary>Directory holding the daily file-only logs written by <see cref="Logging.FileLoggerProvider"/>.</summary>
    public static readonly string LogDirectory = Path.Combine(AppDirectory, "logs");

    /// <summary>Directory holding the package manifests exported from and imported into the app.</summary>
    public static readonly string ManifestsDirectory = Path.Combine(AppDirectory, "manifests");

    /// <summary>
    /// Cache file holding the last full inventory snapshot (written after a successful full load, read by
    /// "Carregar última lista" without running winget). See <c>Menus.InventoryCache</c>.
    /// </summary>
    public static readonly string InventoryCacheFile = Path.Combine(AppDirectory, "inventory-cache.json");
}
