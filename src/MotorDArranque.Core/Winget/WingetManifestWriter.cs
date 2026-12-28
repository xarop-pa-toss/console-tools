using System.Text.Json;
using System.Text.Json.Serialization;
using MotorDArranque.Core.Software;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Serializes a <see cref="PackageManifest"/> into the winget packages schema accepted by
/// <c>winget import --import-file</c>.
/// </summary>
/// <remarks>
/// Packages are grouped by source name. The <c>winget</c> source (also used when
/// <see cref="PackageRequirement.Source"/> is unset) emits the standard winget source details. Other source
/// names are emitted with their name and the same standard identifier/type; the model carries no source
/// location beyond the name, so custom source registrations rely on winget resolving the source by name.
/// </remarks>
internal static class WingetManifestWriter
{
    public const string SchemaUrl = "https://aka.ms/winget-packages.schema.2.0.json";

    private const string DefaultSourceName = "winget";
    private const string DefaultSourceArgument = "https://cdn.winget.microsoft.com/cache";
    private const string DefaultSourceIdentifier = "Microsoft.Winget.Source_8wekyb3d8bbwe";
    private const string DefaultSourceType = "Microsoft.PreIndexed.Package";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    public static string Serialize(IReadOnlyList<PackageRequirement> packages, DateTimeOffset creationDate)
    {
        var sources = packages
            .GroupBy(package => SourceName(package), StringComparer.OrdinalIgnoreCase)
            .Select(group => new ExportSourceDto
            {
                Packages = group.Select(package => new ExportPackageDto
                {
                    PackageIdentifier = package.Id.Trim(),
                    Version = package.Version is { IsKnown: true } ? package.Version.Raw : null,
                }).ToList(),
                SourceDetails = new SourceDetailsDto
                {
                    Argument = group.Key.Equals(DefaultSourceName, StringComparison.OrdinalIgnoreCase)
                        ? DefaultSourceArgument
                        : group.Key,
                    Identifier = DefaultSourceIdentifier,
                    Name = group.Key,
                    Type = DefaultSourceType,
                },
            })
            .ToList();

        var document = new ExportDocumentDto
        {
            Schema = SchemaUrl,
            CreationDate = creationDate,
            Sources = sources,
        };

        return JsonSerializer.Serialize(document, SerializerOptions);
    }

    private static string SourceName(PackageRequirement package)
        => string.IsNullOrWhiteSpace(package.Source) ? DefaultSourceName : package.Source.Trim();

    private sealed class ExportDocumentDto
    {
        [JsonPropertyName("$schema")]
        public string? Schema { get; set; }

        [JsonPropertyName("CreationDate")]
        public DateTimeOffset CreationDate { get; set; }

        [JsonPropertyName("Sources")]
        public List<ExportSourceDto>? Sources { get; set; }
    }

    private sealed class ExportSourceDto
    {
        [JsonPropertyName("Packages")]
        public List<ExportPackageDto>? Packages { get; set; }

        [JsonPropertyName("SourceDetails")]
        public SourceDetailsDto? SourceDetails { get; set; }
    }

    private sealed class ExportPackageDto
    {
        [JsonPropertyName("PackageIdentifier")]
        public string? PackageIdentifier { get; set; }

        [JsonPropertyName("Version")]
        public string? Version { get; set; }
    }

    private sealed class SourceDetailsDto
    {
        [JsonPropertyName("Argument")]
        public string? Argument { get; set; }

        [JsonPropertyName("Identifier")]
        public string? Identifier { get; set; }

        [JsonPropertyName("Name")]
        public string? Name { get; set; }

        [JsonPropertyName("Type")]
        public string? Type { get; set; }
    }
}
