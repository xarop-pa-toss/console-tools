namespace MotorDArranque.Core.Winget;

/// <summary>
/// Configuration for the raw winget adapter. Defaults target unattended operation: exact package ids, silent
/// installers, accepted package/source agreements and no interactive prompts.
/// </summary>
public sealed record WingetOptions
{
    /// <summary>Executable name or path used to invoke winget.</summary>
    public string Executable { get; init; } = "winget";

    /// <summary>Timeout applied to mutating operations (install, uninstall, upgrade, import).</summary>
    public TimeSpan OperationTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Timeout applied to read-only operations (export, show, and export during inventory).</summary>
    public TimeSpan QueryTimeout { get; init; } = TimeSpan.FromMinutes(2);

    /// <summary>Directory for temporary export/import files; <c>null</c> uses the system temp directory.</summary>
    public string? TempDirectory { get; init; }

    /// <summary>Pass <c>--silent</c> to install, uninstall and upgrade.</summary>
    public bool Silent { get; init; } = true;

    /// <summary>Pass <c>--accept-package-agreements</c> (install, upgrade, import) and <c>--accept-source-agreements</c>.</summary>
    public bool AcceptAgreements { get; init; } = true;

    /// <summary>Pass <c>--disable-interactivity</c> so winget never waits on a prompt.</summary>
    public bool DisableInteractivity { get; init; } = true;

    /// <summary>Optional scope passed with <c>--scope</c> to install and upgrade (for example <c>user</c> or <c>machine</c>).</summary>
    public string? Scope { get; init; }
}
