using System.Globalization;
using MotorDArranque.Core.Jobs;
using MotorDArranque.Core.Processes;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Tools;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Headless software tool backed exclusively by the raw <c>winget</c> CLI (decision D0c).
/// Implements <see cref="ISoftwareTool"/>, the catalog lookup capability <see cref="ISoftwareCatalog"/>
/// (<c>winget search</c>) and the general <see cref="ITool"/> surface. No console output, no Spectre markup,
/// no third-party winget library: all progress goes through <see cref="IProgress{T}"/>.
/// </summary>
public sealed class WingetSoftwareTool : ISoftwareTool, ISoftwareCatalog
{
    /// <summary>Stable tool identifier advertised in <see cref="Descriptor"/>.</summary>
    public const string ToolId = "winget";

    private const int MaxStderrDetailLength = 500;

    private readonly IProcessRunner _runner;
    private readonly WingetOptions _options;
    private readonly IWingetInstallMarkerSource? _installMarkers;
    private readonly object _progressGate = new();

    /// <summary>
    /// Creates the tool over <paramref name="runner"/>.
    /// </summary>
    /// <param name="installMarkers">
    /// Source of WinGet install-provenance markers read once per inventory to fill
    /// <see cref="SoftwareItem.InstalledByWingetOrStore"/> (production: <see cref="WindowsRegistryInstallMarkerSource"/>,
    /// registered by the composition root). <c>null</c> means no ARP markers are consulted, so provenance then
    /// reflects only the <c>msstore</c> source. Tests pass a fake source so the real registry is never read.
    /// </param>
    public WingetSoftwareTool(
        IProcessRunner runner,
        WingetOptions? options = null,
        IWingetInstallMarkerSource? installMarkers = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _options = options ?? new WingetOptions();
        _installMarkers = installMarkers;
    }

    public ToolDescriptor Descriptor { get; } = new()
    {
        Id = ToolId,
        DisplayName = "WinGet",
        Version = typeof(WingetSoftwareTool).Assembly.GetName().Version?.ToString() ?? string.Empty,
        Description = "Windows Package Manager software tool driven by the raw winget CLI.",
        Capabilities = [ToolCapabilities.Software],
    };

    /// <summary>
    /// Captures the installed software: runs <c>winget export</c>, drops sources not listed in
    /// <see cref="SoftwareInventoryOptions.Sources"/> (when that allow-list is set), stamps the best-effort
    /// install provenance (<see cref="SoftwareItem.InstalledByWingetOrStore"/>), then resolves each remaining
    /// in-scope package's display name and available version from the catalog when
    /// <see cref="SoftwareInventoryOptions.ResolveAvailableVersions"/> is enabled. Packages outside the lookup
    /// scope (<see cref="SoftwareInventoryOptions.ResolveOnlyInstalledByWingetOrStore"/>) are returned as
    /// exported: no available version, no name, no <c>winget show</c> call.
    /// </summary>
    /// <remarks>
    /// The provenance markers are read once per inventory (never per package, and never a winget call), so the
    /// scan does not add winget work; see <see cref="WingetInstallProvenance"/> for the matching rules and the
    /// best-effort caveat. The scan runs <em>before</em> the catalog lookups, which is what lets
    /// <see cref="SoftwareInventoryOptions.ResolveOnlyInstalledByWingetOrStore"/> scope them to the proven
    /// packages without a second pass, and lets the lookups' <c>item with { ... }</c> copies carry the flag
    /// forward unchanged.
    /// </remarks>
    public async Task<OperationResult<SoftwareState>> GetInventoryAsync(
        SoftwareInventoryOptions? options = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new SoftwareInventoryOptions();
        cancellationToken.ThrowIfCancellationRequested();

        Report(progress, new ToolProgress { Message = "Exporting installed packages." });

        var exported = await ExportItemsAsync(progress, cancellationToken).ConfigureAwait(false);
        if (!exported.IsSuccess)
        {
            return OperationResult<SoftwareState>.Failure(exported.Error!);
        }

        // Filter before the catalog lookups: an excluded source must not cost a winget show call.
        IReadOnlyList<SoftwareItem> items = FilterBySource(exported.Value!, options.Sources);

        // Provenance is stamped from one marker scan of the ARP registry keys (no winget call); it runs after
        // the source filter so excluded packages never cost marker matching, and before the catalog lookups
        // because those return `item with { ... }` copies that carry the flag forward unchanged.
        if (items.Count > 0)
        {
            items = WingetInstallProvenance.Apply(items, _installMarkers?.ReadMarkers() ?? Array.Empty<WingetInstallMarker>());
        }

        if (options.ResolveAvailableVersions && items.Count > 0)
        {
            items = await ResolveAvailableVersionsAsync(items, options, progress, cancellationToken)
                .ConfigureAwait(false);
        }

        Report(progress, new ToolProgress
        {
            Message = "Inventory completed.",
            Completed = items.Count,
            Total = items.Count,
        });

        return OperationResult<SoftwareState>.Success(new SoftwareState
        {
            ToolId = ToolId,
            Items = items,
            CapturedAt = DateTimeOffset.UtcNow,
        });
    }

    /// <summary>
    /// Searches the winget catalog with <c>winget search</c> and returns the parsed table rows.
    /// </summary>
    /// <remarks>
    /// The query is passed as a single <c>ArgumentList</c> entry, so quoting is never hand-built. The run is
    /// bounded by <see cref="WingetOptions.QueryTimeout"/> and honours cancellation. Exit code
    /// <c>NoApplicationsFound</c> is mapped to a successful empty result: a search with zero matches is not a
    /// failure. Output parsing lives in <see cref="WingetSearchParser"/>.
    /// </remarks>
    public async Task<OperationResult<IReadOnlyList<SoftwareSearchResult>>> SearchAsync(
        string query,
        string? source = null,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return OperationResult<IReadOnlyList<SoftwareSearchResult>>.Failure(
                OperationErrorCode.InvalidRequest, "A search query is required.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        string trimmedQuery = query.Trim();
        Report(progress, new ToolProgress { Message = $"Searching the catalog for '{trimmedQuery}'." });

        var arguments = new List<string> { "search", trimmedQuery };
        if (!string.IsNullOrWhiteSpace(source))
        {
            arguments.Add("--source");
            arguments.Add(source.Trim());
        }

        if (_options.AcceptAgreements)
        {
            arguments.Add("--accept-source-agreements");
        }

        if (_options.DisableInteractivity)
        {
            arguments.Add("--disable-interactivity");
        }

        var run = await RunWingetAsync(arguments, _options.QueryTimeout, cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess)
        {
            if (run.Error!.Code == OperationErrorCode.NotFound)
            {
                Report(progress, new ToolProgress { Message = "No matching packages found.", Completed = 0, Total = 0 });
                return OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success([]);
            }

            return OperationResult<IReadOnlyList<SoftwareSearchResult>>.Failure(run.Error!);
        }

        IReadOnlyList<SoftwareSearchResult> results = WingetSearchParser.Parse(run.Value!.StandardOutput);

        Report(progress, new ToolProgress
        {
            Message = $"Catalog search completed: {results.Count} result(s).",
            Completed = results.Count,
            Total = results.Count,
        });

        return OperationResult<IReadOnlyList<SoftwareSearchResult>>.Success(results);
    }

    public Task<OperationResult<SoftwareOperationResult>> InstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => RunPackageOperationAsync(SoftwareOperationKind.Install, request, progress, cancellationToken);

    public Task<OperationResult<SoftwareOperationResult>> UninstallAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => RunPackageOperationAsync(SoftwareOperationKind.Uninstall, request, progress, cancellationToken);

    public Task<OperationResult<SoftwareOperationResult>> UpgradeAsync(
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
        => RunPackageOperationAsync(SoftwareOperationKind.Upgrade, request, progress, cancellationToken);

    public async Task<OperationResult<PackageManifest>> ExportManifestAsync(
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Report(progress, new ToolProgress { Message = "Exporting package manifest." });

        var exported = await ExportItemsAsync(progress, cancellationToken).ConfigureAwait(false);
        if (!exported.IsSuccess)
        {
            return OperationResult<PackageManifest>.Failure(exported.Error!);
        }

        var packages = exported.Value!
            .Select(item => new PackageRequirement
            {
                Id = item.Id,
                Version = item.InstalledVersion is { IsKnown: true } version ? version : null,
                Source = string.IsNullOrEmpty(item.Source) ? null : item.Source,
            })
            .ToList();

        Report(progress, new ToolProgress
        {
            Message = "Package manifest exported.",
            Completed = packages.Count,
            Total = packages.Count,
        });

        return OperationResult<PackageManifest>.Success(new PackageManifest
        {
            Name = "winget-export",
            Packages = packages,
        });
    }

    public async Task<OperationResult> ImportManifestAsync(
        PackageManifest manifest,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<PackageRequirement> packages = manifest.Packages ?? Array.Empty<PackageRequirement>();
        if (packages.Count == 0)
        {
            Report(progress, new ToolProgress
            {
                Message = "Manifest contains no packages; nothing to import.",
                Completed = 0,
                Total = 0,
            });
            return OperationResult.Success();
        }

        foreach (PackageRequirement package in packages)
        {
            if (package is null || string.IsNullOrWhiteSpace(package.Id))
            {
                return OperationResult.Failure(
                    OperationErrorCode.InvalidRequest,
                    "Every manifest package must have a non-empty identifier.");
            }
        }

        string? importPath = null;
        try
        {
            try
            {
                importPath = CreateTempFilePath("import", ".json");
                string json = WingetManifestWriter.Serialize(packages, DateTimeOffset.UtcNow);
                await File.WriteAllTextAsync(importPath, json, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return OperationResult.Failure(
                    OperationErrorCode.IoError, "Could not write the temporary winget import file.", ex.Message);
            }

            var arguments = new List<string> { "import", "--import-file", importPath };
            if (_options.AcceptAgreements)
            {
                arguments.Add("--accept-package-agreements");
                arguments.Add("--accept-source-agreements");
            }

            if (_options.DisableInteractivity)
            {
                arguments.Add("--disable-interactivity");
            }

            Report(progress, new ToolProgress
            {
                Message = $"Importing {packages.Count} package(s).",
                Completed = 0,
                Total = packages.Count,
            });

            var run = await RunWingetAsync(arguments, _options.OperationTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (!run.IsSuccess)
            {
                return OperationResult.Failure(run.Error!);
            }

            Report(progress, new ToolProgress
            {
                Message = "Manifest import completed.",
                Completed = packages.Count,
                Total = packages.Count,
            });
            return OperationResult.Success();
        }
        finally
        {
            if (importPath is not null)
            {
                TryDeleteFile(importPath);
            }
        }
    }

    public async Task<OperationResult<ToolOperationResult>> ExecuteAsync(
        OperationRequest request,
        IProgress<ToolProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!string.IsNullOrEmpty(request.ToolId)
            && !string.Equals(request.ToolId, ToolId, StringComparison.OrdinalIgnoreCase))
        {
            return OperationResult<ToolOperationResult>.Failure(
                OperationErrorCode.InvalidRequest,
                $"Tool '{ToolId}' cannot execute a request addressed to tool '{request.ToolId}'.");
        }

        if (request.Operation is not (SoftwareOperations.Install or SoftwareOperations.Uninstall or SoftwareOperations.Upgrade))
        {
            return OperationResult<ToolOperationResult>.Failure(
                OperationErrorCode.NotSupported,
                $"Operation '{request.Operation}' is not supported by tool '{ToolId}'.");
        }

        IReadOnlyDictionary<string, string> arguments = request.Arguments ?? new Dictionary<string, string>();
        arguments.TryGetValue(SoftwareOperations.IdArgument, out string? id);
        arguments.TryGetValue(SoftwareOperations.VersionArgument, out string? versionText);
        arguments.TryGetValue(SoftwareOperations.SourceArgument, out string? source);

        var packageRequest = new SoftwarePackageRequest
        {
            Id = id ?? string.Empty,
            Version = string.IsNullOrWhiteSpace(versionText) ? null : SoftwareVersion.Parse(versionText),
            Source = string.IsNullOrWhiteSpace(source) ? null : source,
        };

        OperationResult<SoftwareOperationResult> result = request.Operation switch
        {
            SoftwareOperations.Install => await InstallAsync(packageRequest, progress, cancellationToken).ConfigureAwait(false),
            SoftwareOperations.Uninstall => await UninstallAsync(packageRequest, progress, cancellationToken).ConfigureAwait(false),
            _ => await UpgradeAsync(packageRequest, progress, cancellationToken).ConfigureAwait(false),
        };

        if (!result.IsSuccess)
        {
            return OperationResult<ToolOperationResult>.Failure(result.Error!);
        }

        SoftwareOperationResult value = result.Value!;
        return OperationResult<ToolOperationResult>.Success(new ToolOperationResult
        {
            ToolId = ToolId,
            Operation = request.Operation,
            Message = value.Message,
            Output = new Dictionary<string, string>
            {
                ["packageId"] = value.PackageId,
                ["operation"] = value.Operation.ToString(),
                ["exitCode"] = (value.ExitCode ?? 0).ToString(CultureInfo.InvariantCulture),
            },
        });
    }

    /// <summary>
    /// Applies <see cref="SoftwareInventoryOptions.Sources"/>: an unset or effectively empty allow-list keeps
    /// every item; otherwise only items whose source is in the list survive (case-insensitive, blank entries
    /// in the list ignored). Items with an empty source are excluded once a filter is active.
    /// </summary>
    private static IReadOnlyList<SoftwareItem> FilterBySource(
        IReadOnlyList<SoftwareItem> items,
        IReadOnlyList<string>? sources)
    {
        if (sources is null || sources.Count == 0)
        {
            return items;
        }

        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string source in sources)
        {
            if (!string.IsNullOrWhiteSpace(source))
            {
                allowed.Add(source.Trim());
            }
        }

        if (allowed.Count == 0)
        {
            return items;
        }

        return items
            .Where(item => allowed.Contains(item.Source.Trim()))
            .ToList();
    }

    private async Task<OperationResult<SoftwareOperationResult>> RunPackageOperationAsync(
        SoftwareOperationKind kind,
        SoftwarePackageRequest request,
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Id))
        {
            return OperationResult<SoftwareOperationResult>.Failure(
                OperationErrorCode.InvalidRequest, "A package identifier is required.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        List<string> arguments = BuildPackageOperationArguments(kind, request);
        string verb = Verb(kind);

        Report(progress, new ToolProgress { PackageId = request.Id, Message = $"Starting winget {verb}." });

        var run = await RunWingetAsync(arguments, _options.OperationTimeout, cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess)
        {
            Report(progress, new ToolProgress { PackageId = request.Id, Message = $"winget {verb} failed." });
            return OperationResult<SoftwareOperationResult>.Failure(run.Error!);
        }

        Report(progress, new ToolProgress { PackageId = request.Id, Message = $"winget {verb} succeeded." });

        return OperationResult<SoftwareOperationResult>.Success(new SoftwareOperationResult
        {
            PackageId = request.Id,
            Operation = kind,
            ExitCode = run.Value!.ExitCode,
        });
    }

    private List<string> BuildPackageOperationArguments(SoftwareOperationKind kind, SoftwarePackageRequest request)
    {
        var arguments = new List<string>
        {
            Verb(kind),
            "--id", request.Id,
            "--exact",
        };

        if (request.Version is { IsKnown: true } version)
        {
            arguments.Add("--version");
            arguments.Add(version.Raw);
        }

        if (!string.IsNullOrWhiteSpace(request.Source))
        {
            arguments.Add("--source");
            arguments.Add(request.Source);
        }

        if (_options.Silent)
        {
            arguments.Add("--silent");
        }

        if (_options.AcceptAgreements && kind != SoftwareOperationKind.Uninstall)
        {
            arguments.Add("--accept-package-agreements");
        }

        if (_options.AcceptAgreements)
        {
            arguments.Add("--accept-source-agreements");
        }

        if (_options.DisableInteractivity)
        {
            arguments.Add("--disable-interactivity");
        }

        if (kind != SoftwareOperationKind.Uninstall && !string.IsNullOrWhiteSpace(_options.Scope))
        {
            arguments.Add("--scope");
            arguments.Add(_options.Scope);
        }

        return arguments;
    }

    private async Task<OperationResult<IReadOnlyList<SoftwareItem>>> ExportItemsAsync(
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken)
    {
        string? exportPath = null;
        try
        {
            try
            {
                exportPath = CreateTempFilePath("export", ".json");

                // Never read an output file from an earlier run: remove anything at this path before invoking winget.
                if (File.Exists(exportPath))
                {
                    File.Delete(exportPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                    OperationErrorCode.IoError, "Could not prepare the temporary winget export file.", ex.Message);
            }

            var arguments = new List<string> { "export", "--include-versions", "--output", exportPath };
            if (_options.AcceptAgreements)
            {
                arguments.Add("--accept-source-agreements");
            }

            if (_options.DisableInteractivity)
            {
                arguments.Add("--disable-interactivity");
            }

            var run = await RunWingetAsync(arguments, _options.QueryTimeout, cancellationToken).ConfigureAwait(false);
            if (!run.IsSuccess)
            {
                return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(run.Error!);
            }

            if (!File.Exists(exportPath))
            {
                return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                    OperationErrorCode.IoError,
                    "winget export reported success but did not write the export file.",
                    exportPath);
            }

            string json;
            try
            {
                json = await File.ReadAllTextAsync(exportPath, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                    OperationErrorCode.IoError, "Could not read the winget export file.", ex.Message);
            }

            var parsed = WingetExportParser.Parse(json);
            if (!parsed.IsSuccess)
            {
                return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(parsed.Error!);
            }

            Report(progress, new ToolProgress
            {
                Message = "Installed packages exported.",
                Completed = parsed.Value!.Count,
                Total = parsed.Value!.Count,
            });

            return parsed;
        }
        finally
        {
            if (exportPath is not null)
            {
                TryDeleteFile(exportPath);
            }
        }
    }

    private async Task<IReadOnlyList<SoftwareItem>> ResolveAvailableVersionsAsync(
        IReadOnlyList<SoftwareItem> items,
        SoftwareInventoryOptions options,
        IProgress<ToolProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Packages outside the lookup scope are carried into the result untouched: same exported item, so
        // AvailableVersion stays null and the provenance flag is preserved. No winget show call for them.
        SoftwareItem[] results = items.ToArray();
        List<int> inScope = [];
        for (int i = 0; i < items.Count; i++)
        {
            if (IsInLookupScope(items[i], options))
            {
                inScope.Add(i);
            }
        }

        if (inScope.Count == 0)
        {
            Report(progress, new ToolProgress { Message = "Available-version lookups skipped: no package is in scope." });
            return results;
        }

        int maxDegreeOfParallelism = Math.Clamp(options.MaxDegreeOfParallelism, 1, 32);
        using var gate = new SemaphoreSlim(maxDegreeOfParallelism, maxDegreeOfParallelism);
        int completed = 0;
        int total = inScope.Count;

        var tasks = new Task[inScope.Count];
        for (int i = 0; i < inScope.Count; i++)
        {
            int index = inScope[i];
            SoftwareItem item = items[index];
            tasks[i] = ResolveAsync(index, item);
        }

        await Task.WhenAll(tasks).ConfigureAwait(false);
        return results;

        async Task ResolveAsync(int index, SoftwareItem item)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                SoftwareItem updated = await ResolveOneAsync(item, cancellationToken).ConfigureAwait(false);
                results[index] = updated;

                int done = Interlocked.Increment(ref completed);
                Report(progress, new ToolProgress
                {
                    PackageId = item.Id,
                    Message = updated.AvailableVersion is not null
                        ? $"Available version resolved: {updated.AvailableVersion}."
                        : "Available version lookup failed; package left unresolved.",
                    Completed = done,
                    Total = total,
                });
            }
            finally
            {
                gate.Release();
            }
        }
    }

    /// <summary>
    /// True when <paramref name="item"/> may be looked up in the catalog: the scope is unrestricted (the
    /// default) or the package is proven to have been installed by WinGet or the Store. The provenance flag is
    /// already stamped when this runs (one marker scan before the lookups), so the decision costs nothing.
    /// </summary>
    private static bool IsInLookupScope(SoftwareItem item, SoftwareInventoryOptions options)
        => !options.ResolveOnlyInstalledByWingetOrStore || item.InstalledByWingetOrStore;

    private async Task<SoftwareItem> ResolveOneAsync(SoftwareItem item, CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "show", "--id", item.Id, "--exact" };
        if (_options.AcceptAgreements)
        {
            arguments.Add("--accept-source-agreements");
        }

        if (_options.DisableInteractivity)
        {
            arguments.Add("--disable-interactivity");
        }

        var run = await RunWingetAsync(arguments, _options.QueryTimeout, cancellationToken).ConfigureAwait(false);
        if (!run.IsSuccess)
        {
            // A single failed catalog lookup does not fail the inventory; the item simply stays unresolved.
            return item;
        }

        WingetShowInfo info = WingetShowParser.Parse(run.Value!.StandardOutput, item.Id);
        return item with
        {
            Name = !string.IsNullOrWhiteSpace(info.Name) ? info.Name : item.Name,
            AvailableVersion = info.Version,
        };
    }

    /// <summary>
    /// Runs winget and normalizes the process outcome: cancellation throws, every other expected failure is
    /// returned as a failed result. On success the returned value is the raw process result (exit code 0).
    /// </summary>
    private async Task<OperationResult<ProcessRunResult>> RunWingetAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var request = new ProcessRunRequest
        {
            FileName = _options.Executable,
            Arguments = arguments,
            Timeout = timeout,
        };

        ProcessRunResult result = await _runner.RunAsync(request, cancellationToken).ConfigureAwait(false);

        if (result.Cancelled)
        {
            throw new OperationCanceledException("winget operation was cancelled.", cancellationToken);
        }

        if (!result.Started)
        {
            return OperationResult<ProcessRunResult>.Failure(
                OperationErrorCode.ToolUnavailable,
                $"Could not start '{_options.Executable}': {result.StartFailureMessage ?? "unknown start failure"}.");
        }

        if (result.TimedOut)
        {
            return OperationResult<ProcessRunResult>.Failure(
                OperationErrorCode.Timeout,
                $"winget did not complete within {timeout}.");
        }

        if (result.ExitCode != 0)
        {
            string description = WingetExitCodes.Describe(result.ExitCode);
            string detail = $"winget exit code {result.ExitCode}";
            string stderr = result.StandardError.Trim();
            if (stderr.Length > 0)
            {
                detail += $"; stderr: {Truncate(stderr, MaxStderrDetailLength)}";
            }

            return OperationResult<ProcessRunResult>.Failure(
                WingetExitCodes.MapToErrorCode(result.ExitCode),
                description,
                detail);
        }

        return OperationResult<ProcessRunResult>.Success(result);
    }

    private string CreateTempFilePath(string kind, string extension)
    {
        string directory = string.IsNullOrWhiteSpace(_options.TempDirectory)
            ? Path.GetTempPath()
            : _options.TempDirectory;
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, $"mda-winget-{kind}-{Guid.NewGuid():N}{extension}");
    }

    private void Report(IProgress<ToolProgress>? progress, ToolProgress value)
    {
        if (progress is null)
        {
            return;
        }

        // Progress callbacks may be invoked from many worker tasks; serialize them so any IProgress<T>
        // implementation (not only thread-safe ones) observes a single, ordered stream.
        lock (_progressGate)
        {
            progress.Report(value);
        }
    }

    private static string Verb(SoftwareOperationKind kind) => kind switch
    {
        SoftwareOperationKind.Install => "install",
        SoftwareOperationKind.Uninstall => "uninstall",
        SoftwareOperationKind.Upgrade => "upgrade",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported software operation kind."),
    };

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength), "...");

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup of a temporary file; ignore.
        }
    }
}
