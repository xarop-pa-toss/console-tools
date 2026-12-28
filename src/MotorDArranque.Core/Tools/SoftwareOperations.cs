namespace MotorDArranque.Core.Tools;

/// <summary>
/// Operation names and argument keys used by software tools on the general (<see cref="ITool.ExecuteAsync"/>) surface.
/// </summary>
public static class SoftwareOperations
{
    /// <summary>Installs a package. Arguments: <see cref="IdArgument"/>, optional <see cref="VersionArgument"/>, <see cref="SourceArgument"/>.</summary>
    public const string Install = "software.install";

    /// <summary>Uninstalls a package. Arguments: <see cref="IdArgument"/>, optional <see cref="VersionArgument"/>, <see cref="SourceArgument"/>.</summary>
    public const string Uninstall = "software.uninstall";

    /// <summary>Upgrades a package. Arguments: <see cref="IdArgument"/>, optional <see cref="VersionArgument"/>, <see cref="SourceArgument"/>.</summary>
    public const string Upgrade = "software.upgrade";

    /// <summary>Argument key: package identifier.</summary>
    public const string IdArgument = "id";

    /// <summary>Argument key: exact package version.</summary>
    public const string VersionArgument = "version";

    /// <summary>Argument key: package source name.</summary>
    public const string SourceArgument = "source";
}
