using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Mindweave.Desktop.Services;

/// <summary>
/// Whether the Windows taskbar is light or dark, which can differ from the applications' mode: Settings › Personalization ›
/// Colors lets the user choose "Windows mode" apart from "app mode". The notification area does not colour an icon, so the
/// tray item draws its own for the taskbar it sits on. Windows tells every window when either mode changes; Avalonia passes
/// that on as a change of the platform's colours, and the item asks again then.
/// </summary>
internal static class TaskbarTheme
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>Whether the taskbar is light; false (dark, the Windows 10 default) when it cannot be read and off Windows.</summary>
    public static bool IsLight() => OperatingSystem.IsWindows() && ReadLight();

    [SupportedOSPlatform("windows")]
    private static bool ReadLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }
}
