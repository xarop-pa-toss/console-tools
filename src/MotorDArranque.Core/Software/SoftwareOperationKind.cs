using System.Text.Json.Serialization;

namespace MotorDArranque.Core.Software;

/// <summary>Kind of package-level software operation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SoftwareOperationKind>))]
public enum SoftwareOperationKind
{
    Install,
    Uninstall,
    Upgrade,
}
