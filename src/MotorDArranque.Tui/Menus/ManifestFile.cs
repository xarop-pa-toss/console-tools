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
/// <see cref="PackageManifest"/> would silently succeed with zero packages.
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
