using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Mindweave.Application.Quotes;

namespace Mindweave.Infrastructure.Platform;

/// <summary>The current user's list of programs Windows starts at sign-in, as far as starting Mindweave needs it.</summary>
internal interface IRunKey
{
    /// <summary>The command kept under <paramref name="name"/>; null when there is none.</summary>
    string? Command(string name);

    void SetCommand(string name, string command);

    void Delete(string name);

    /// <summary>Whether the user turned the entry off in Settings › Apps › Startup or in Task Manager.</summary>
    bool TurnedOff(string name);
}

/// <summary>
/// Starting at sign-in on Windows: a value under the current user's <c>Run</c> key that starts this Mindweave.exe. Windows
/// keeps the user's own switch for it in <c>StartupApproved</c>; when the user turned it off there, Mindweave says so and
/// opens that page rather than writing over the user's choice. A build not run as Mindweave.exe (a test, <c>dotnet</c> on a
/// DLL) cannot start at sign-in. Each channel has its own entry, so a daily build and a release build do not replace each other.
/// </summary>
internal sealed partial class WindowsLoginItem(ILogger logger, IRunKey runKey, string? executable, string channel) : ILoginItem
{
    /// <summary>The name of the entry: "Mindweave" for a release build, the channel added for the others.</summary>
    internal string Name { get; } = channel is "release" or "" ? "Mindweave" : $"Mindweave ({channel})";

    public LoginItemState State => StateOf(Command(executable), runKey.Command(Name), runKey.TurnedOff(Name));

    public LoginItemState Turn(bool start)
    {
        if (Command(executable) is not { } command)
        {
            return LoginItemState.NotAvailable;
        }

        try
        {
            if (start)
            {
                runKey.SetCommand(Name, command);
            }
            else
            {
                runKey.Delete(Name);
            }
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            LogSetFailed(logger, start, failure);
        }

        return State;
    }

    public void OpenSystemSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception failure)
        {
            LogSettingsFailed(logger, failure);
        }
    }

    /// <summary>The command that starts <paramref name="executable"/>; null when it is not Mindweave.exe.</summary>
    internal static string? Command(string? executable) =>
        executable is not null && string.Equals(Path.GetFileName(executable.Replace('\\', '/')), "Mindweave.exe", StringComparison.OrdinalIgnoreCase)
            ? $"\"{executable}\""
            : null;

    /// <summary>
    /// The state for what the <c>Run</c> key holds: on when it starts this executable, waiting for the user when they turned
    /// it off in Windows' own settings, off otherwise (no entry, or one for a copy elsewhere, which turning on replaces).
    /// </summary>
    internal static LoginItemState StateOf(string? ours, string? kept, bool turnedOff)
    {
        if (ours is null)
        {
            return LoginItemState.NotAvailable;
        }

        if (kept is null || !string.Equals(Unquoted(kept), Unquoted(ours), StringComparison.OrdinalIgnoreCase))
        {
            return LoginItemState.Off;
        }

        return turnedOff ? LoginItemState.NeedsApproval : LoginItemState.On;

        static string Unquoted(string command) => command.Trim().Trim('"').Trim();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows did not take starting at sign-in {Start}")]
    private static partial void LogSetFailed(ILogger logger, bool start, Exception failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows' settings for the applications that start at sign-in did not open")]
    private static partial void LogSettingsFailed(ILogger logger, Exception failure);
}

/// <summary>The real keys: <c>HKCU\…\Run</c> and the user's switch for it, <c>HKCU\…\Explorer\StartupApproved\Run</c>.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsRunKey : IRunKey
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public string? Command(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run);
        return key?.GetValue(name) as string;
    }

    public void SetCommand(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Run);
        key.SetValue(name, command, RegistryValueKind.String);
    }

    public void Delete(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Run, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>The first byte of the switch is even when the entry is on (2, 6) and odd when the user turned it off (3, 7).</summary>
    public bool TurnedOff(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Approved);
        return key?.GetValue(name) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1;
    }
}
