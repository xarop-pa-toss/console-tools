using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace MotorDArranque.Core.Winget;

/// <summary>
/// Reads WinGet install-provenance markers from the Windows Add/Remove Programs (Uninstall) registry keys:
/// the 64-bit and 32-bit HKLM views plus the current user hive.
/// </summary>
/// <remarks>
/// Defensive by design: a missing key, a missing value, an unreadable entry or a denied hive is skipped and
/// contributes no markers — provenance is best effort and must never fail an inventory. Windows-only code;
/// the class is annotated with <see cref="SupportedOSPlatformAttribute"/> and also guards at runtime so it is
/// safe to construct on any platform.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryInstallMarkerSource : IWingetInstallMarkerSource
{
    private const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string PackageIdentifierValue = "WinGetPackageIdentifier";
    private const string InstallSourceValue = "InstallSource";
    private const string UninstallStringValue = "UninstallString";

    private static readonly (RegistryHive Hive, RegistryView View)[] Locations =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32),
        (RegistryHive.CurrentUser, RegistryView.Default),
    ];

    /// <inheritdoc />
    public IReadOnlyList<WingetInstallMarker> ReadMarkers()
    {
        if (!OperatingSystem.IsWindows())
        {
            return Array.Empty<WingetInstallMarker>();
        }

        var markers = new List<WingetInstallMarker>();
        foreach ((RegistryHive hive, RegistryView view) in Locations)
        {
            ReadHive(hive, view, markers);
        }

        return markers;
    }

    private static void ReadHive(RegistryHive hive, RegistryView view, List<WingetInstallMarker> markers)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? uninstall = baseKey.OpenSubKey(UninstallPath);
            if (uninstall is null)
            {
                return;
            }

            foreach (string entryName in uninstall.GetSubKeyNames())
            {
                ReadEntry(uninstall, entryName, markers);
            }
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            // An unreadable hive simply contributes no markers (best effort).
        }
    }

    private static void ReadEntry(RegistryKey uninstall, string entryName, List<WingetInstallMarker> markers)
    {
        try
        {
            using RegistryKey? entry = uninstall.OpenSubKey(entryName);
            if (entry is null)
            {
                return;
            }

            string? packageId = ReadString(entry, PackageIdentifierValue);
            string? installSource = ReadString(entry, InstallSourceValue);
            string? uninstallString = ReadString(entry, UninstallStringValue);

            if (packageId is null && installSource is null && uninstallString is null)
            {
                return;
            }

            markers.Add(new WingetInstallMarker
            {
                PackageIdentifier = packageId,
                InstallSource = installSource,
                UninstallString = uninstallString,
            });
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // A single unreadable entry does not stop the scan.
        }
    }

    private static string? ReadString(RegistryKey entry, string name)
    {
        try
        {
            // DoNotExpandEnvironmentNames: the raw value is what the matching rules expect.
            return entry.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}
