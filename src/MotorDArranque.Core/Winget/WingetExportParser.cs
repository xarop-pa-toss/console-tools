using System.Text.Json;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Pure parser for the JSON document written by <c>winget export --include-versions</c>.
/// </summary>
public static class WingetExportParser
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Parses a winget export document into installed-package items. Every package listed in an export file is
    /// installed, so <see cref="SoftwareItem.InstalledVersion"/> is never <c>null</c>: a missing or empty
    /// version becomes <see cref="SoftwareVersion.Unknown"/>. The export format carries no display name, so
    /// <see cref="SoftwareItem.Name"/> is empty and <see cref="SoftwareItem.AvailableVersion"/> is <c>null</c>.
    /// </summary>
    /// <remarks>
    /// Tolerant by design: a leading UTF-8 BOM is ignored, missing sources or packages yield an empty list,
    /// entries without an identifier are skipped, and malformed JSON is returned as a
    /// <see cref="OperationErrorCode.ParseError"/> failure instead of throwing.
    /// </remarks>
    public static OperationResult<IReadOnlyList<SoftwareItem>> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                OperationErrorCode.ParseError, "Winget export JSON is empty.");
        }

        var cleaned = json.TrimStart('\uFEFF');

        WingetExportDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<WingetExportDocument>(cleaned, SerializerOptions);
        }
        catch (JsonException ex)
        {
            return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                OperationErrorCode.ParseError, "Winget export JSON is invalid.", ex.Message);
        }

        if (document is null)
        {
            return OperationResult<IReadOnlyList<SoftwareItem>>.Failure(
                OperationErrorCode.ParseError, "Winget export JSON is null.");
        }

        var items = new List<SoftwareItem>();
        foreach (var source in document.Sources ?? [])
        {
            if (source?.Packages is null)
            {
                continue;
            }

            string sourceName = source.SourceDetails?.Name?.Trim() ?? string.Empty;
            foreach (var package in source.Packages)
            {
                string? id = package?.PackageIdentifier?.Trim();
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                string versionText = package!.Version?.Trim() ?? string.Empty;
                SoftwareVersion installedVersion = versionText.Length == 0
                    ? SoftwareVersion.Unknown
                    : SoftwareVersion.Parse(versionText);

                items.Add(new SoftwareItem
                {
                    Id = id,
                    InstalledVersion = installedVersion,
                    Source = sourceName,
                });
            }
        }

        return OperationResult<IReadOnlyList<SoftwareItem>>.Success(items);
    }

    private sealed class WingetExportDocument
    {
        public List<WingetExportSource?>? Sources { get; set; }
    }

    private sealed class WingetExportSource
    {
        public List<WingetExportPackage?>? Packages { get; set; }

        public WingetSourceDetails? SourceDetails { get; set; }
    }

    private sealed class WingetExportPackage
    {
        public string? PackageIdentifier { get; set; }

        public string? Version { get; set; }
    }

    private sealed class WingetSourceDetails
    {
        public string? Name { get; set; }
    }
}
