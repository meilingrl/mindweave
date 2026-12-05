using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;

namespace Mindweave.Infrastructure.Platform;

/// <summary>Starting at login on the platform Mindweave runs on (requirements §10.11.1: macOS first; Windows on trial).</summary>
public static class LoginItems
{
    /// <param name="channel">The build's channel: on Windows each channel has its own entry.</param>
    public static ILoginItem ForPlatform(ILogger logger, string channel = "release") =>
        OperatingSystem.IsMacOS() ? new MacLoginItem(logger)
        : OperatingSystem.IsWindows() ? new WindowsLoginItem(logger, new WindowsRunKey(), Environment.ProcessPath, channel)
        : new NoLoginItem();

    private sealed class NoLoginItem : ILoginItem
    {
        public LoginItemState State => LoginItemState.NotAvailable;

        public LoginItemState Turn(bool start) => LoginItemState.NotAvailable;

        public void OpenSystemSettings()
        {
        }
    }
}

/// <summary>
/// The application itself as a login item, through ServiceManagement's <c>SMAppService.mainAppService</c> (macOS 13 and
/// later). It shows in System Settings › General › Login Items, where the user can turn it off too. Only an application
/// bundle can be one: a build run from the command line is not available.
/// </summary>
internal sealed partial class MacLoginItem(ILogger logger) : ILoginItem
{
    public LoginItemState State => StateOf(MacNative.LoginItemStatus());

    /// <summary>
    /// The state for the system's status of the main application. Never registered is "not found" to macOS, not "not
    /// registered", so both are off; only a build that is not an application bundle is not available.
    /// </summary>
    internal static LoginItemState StateOf(nint status) => status switch
    {
        MacNative.LoginItemEnabled => LoginItemState.On,
        MacNative.LoginItemRequiresApproval => LoginItemState.NeedsApproval,
        MacNative.LoginItemNotRegistered or MacNative.LoginItemNotFound => LoginItemState.Off,
        _ => LoginItemState.NotAvailable,
    };

    public LoginItemState Turn(bool start)
    {
        if (State == LoginItemState.NotAvailable)
        {
            return LoginItemState.NotAvailable;
        }

        if (!MacNative.SetLoginItem(start))
        {
            LogSetFailed(logger, start);
        }

        return State;
    }

    public void OpenSystemSettings() => MacNative.OpenLoginItemsSettings();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system did not take starting at login {Start}")]
    private static partial void LogSetFailed(ILogger logger, bool start);
}
