using System.Text.Json;
using Microsoft.Extensions.Logging;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Persists the last full inventory snapshot (<see cref="SoftwareState"/> JSON) under the app directory so
/// "Carregar última lista" can show it without running winget again.
/// </summary>
/// <remarks>
/// The snapshot is written after a successful full load and read at most once per process (the loaded state
/// is then kept in memory, and <see cref="Save"/> replaces it). Caching is best effort by design: a missing,
/// unreadable or corrupt file means "no cached list" (which hides "Carregar última lista" from the menu) and
/// an unwritable file only logs a warning — neither may fail the inventory flow.
/// </remarks>
public sealed class InventoryCache
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _path;
    private readonly ILogger<InventoryCache> _logger;
    private SoftwareState? _state;
    private bool _loaded;

    public InventoryCache(string path, ILogger<InventoryCache> logger)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>Full path of the cache file.</summary>
    public string Path => _path;

    /// <summary>
    /// Returns the cached snapshot, reading the file on first use. <c>null</c> when no usable cache exists
    /// (missing, unreadable or corrupt).
    /// </summary>
    public SoftwareState? GetState()
    {
        if (!_loaded)
        {
            _state = ReadFromDisk();
            _loaded = true;
        }

        return _state;
    }

    /// <summary>
    /// Stores <paramref name="state"/> as the new cache (in memory and on disk). A write failure only logs a
    /// warning: the in-memory snapshot stays available for the rest of the session.
    /// </summary>
    public void Save(SoftwareState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        _state = state;
        _loaded = true;

        try
        {
            string? directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_path, JsonSerializer.Serialize(state));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Inventory cache: could not write {Path}.", _path);
        }
    }

    private SoftwareState? ReadFromDisk()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return null;
            }

            string json = File.ReadAllText(_path);
            SoftwareState? state = JsonSerializer.Deserialize<SoftwareState>(json, SerializerOptions);
            if (state?.Items is null)
            {
                _logger.LogWarning("Inventory cache: {Path} did not contain a snapshot; ignoring it.", _path);
                return null;
            }

            _logger.LogInformation(
                "Inventory cache: loaded {Count} package(s) captured at {CapturedAt}.",
                state.Items.Count,
                state.CapturedAt);
            return state;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Inventory cache: {Path} is unreadable; ignoring it.", _path);
            return null;
        }
    }
}
