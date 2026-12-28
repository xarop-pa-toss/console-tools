using System.Text.Json;
using System.Text.Json.Serialization;

namespace MotorDArranque.Core.Software;

/// <summary>
/// Serializes <see cref="SoftwareVersion"/> as its raw string (for example <c>"1.2.3-beta"</c> or
/// <c>"Unknown"</c>) so the contract stays human-readable and provider-neutral.
/// </summary>
public sealed class SoftwareVersionJsonConverter : JsonConverter<SoftwareVersion>
{
    public override SoftwareVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return null!;
            case JsonTokenType.String:
                return SoftwareVersion.Parse(reader.GetString());
            case JsonTokenType.Number:
            {
                using var document = JsonDocument.ParseValue(ref reader);
                return SoftwareVersion.Parse(document.RootElement.GetRawText());
            }
            default:
                throw new JsonException(
                    $"Expected a string or number for {nameof(SoftwareVersion)}, but found {reader.TokenType}.");
        }
    }

    public override void Write(Utf8JsonWriter writer, SoftwareVersion value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.Raw);
        }
    }
}
