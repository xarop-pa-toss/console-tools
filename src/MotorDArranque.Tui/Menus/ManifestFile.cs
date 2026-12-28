using System.Globalization;
using System.Text;
using System.Text.Json;
using MotorDArranque.Core.Results;
using MotorDArranque.Core.Software;
using MotorDArranque.Core.Winget;

namespace MotorDArranque.Tui.Menus;

/// <summary>
/// Reads and writes manifest files for the Packages menu.
/// </summary>
/// <remarks>
/// Two input shapes are accepted: the app's own <see cref="PackageManifest"/> JSON (what export writes) and
/// a raw <c>winget export</c> file, parsed by Core's <see cref="WingetExportParser"/>. The shapes are told
/// apart by the winget export's <c>Sources</c> property, because deserialising a winget export straight into
/// <see cref="PackageManifest"/> would silently succeed with zero packages. It also names the files written
/// by the package builder (<see cref="FileNameFor"/>).
/// </remarks>
internal static class ManifestFile
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    /// <summary>Serializes a manifest as indented JSON.</summary>
    public static string Serialize(PackageManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return JsonSerializer.Serialize(manifest, SerializerOptions);
    }

    /// <summary>
    /// Builds a safe file name for a package created with the builder:
    /// <c>package-&lt;name&gt;-&lt;timestamp&gt;.json</c>. The name is lower-cased and reduced to letters,
    /// digits, hyphens and underscores; any other character (space, punctuation, separators, dots) becomes a
    /// single hyphen. A name with no usable characters falls back to <c>pacote</c>.
    /// </summary>
    public static string FileNameFor(string? name, DateTime timestamp)
    {
        var builder = new StringBuilder();

        foreach (char c in (name ?? string.Empty).Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                builder.Append(char.ToLowerInvariant(c));
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        string slug = builder.ToString().Trim('-');
        if (slug.Length == 0)
        {
            slug = "pacote";
        }

        string stamp = timestamp.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        return $"package-{slug}-{stamp}.json";
    }

    /// <summary>Parses manifest JSON; accepts the app manifest shape and the winget export shape.</summary>
    public static OperationResult<PackageManifest> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return OperationResult<PackageManifest>.Failure(
                OperationErrorCode.ParseError, "The manifest file is empty.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return OperationResult<PackageManifest>.Failure(
                OperationErrorCode.ParseError, "The file is not valid JSON.", ex.Message);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return OperationResult<PackageManifest>.Failure(
                    OperationErrorCode.ParseError, "The file is not a JSON object.");
            }

            if (document.RootElement.TryGetProperty("Sources", out _))
            {
                return FromWingetExport(json);
            }
        }

        try
        {
            PackageManifest? manifest = JsonSerializer.Deserialize<PackageManifest>(json);
            return manifest is null
                ? OperationResult<PackageManifest>.Failure(
                    OperationErrorCode.ParseError, "The file did not contain a manifest.")
                : OperationResult<PackageManifest>.Success(manifest);
        }
        catch (JsonException ex)
        {
            return OperationResult<PackageManifest>.Failure(
                OperationErrorCode.ParseError, "The file is not a valid package manifest.", ex.Message);
        }
    }

    private static OperationResult<PackageManifest> FromWingetExport(string json)
    {
        OperationResult<IReadOnlyList<SoftwareItem>> parsed = WingetExportParser.Parse(json);
        if (!parsed.IsSuccess || parsed.Value is null)
        {
            return OperationResult<PackageManifest>.Failure(
                parsed.Error ?? new OperationError
                {
                    Code = OperationErrorCode.ParseError,
                    Message = "The winget export file could not be parsed.",
                });
        }

        var packages = parsed.Value
            .Select(item => new PackageRequirement
            {
                Id = item.Id,
                Version = item.InstalledVersion is { IsKnown: true } version ? version : null,
                Source = string.IsNullOrWhiteSpace(item.Source) ? null : item.Source,
            })
            .ToList();

        return OperationResult<PackageManifest>.Success(new PackageManifest
        {
            Name = "winget-export",
            Packages = packages,
        });
    }
}
