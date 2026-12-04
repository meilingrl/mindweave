namespace Mindweave.Application.Quotes;

/// <summary>Whether Mindweave starts at login (requirements §10.11.1: a setting, off by default).</summary>
public enum LoginItemState
{
    /// <summary>This build cannot start at login: not an installed application, or a platform without it here.</summary>
    NotAvailable,

    Off,

    On,

    /// <summary>Turned on, but the system waits for the user to allow it in its own settings.</summary>
    NeedsApproval,
}

/// <summary>
/// Starting at login, kept by the system, not in Mindweave's preferences: the user can also change it in the system's own
/// settings, and the system's answer is what holds (architecture §18.3).
/// </summary>
public interface ILoginItem
{
    /// <summary>What the system says now.</summary>
    LoginItemState State { get; }

    /// <summary>Turns starting at login on (<paramref name="start"/>) or off; returns what the system says afterwards.</summary>
    LoginItemState Turn(bool start);

    /// <summary>The system's settings for the applications that start at login.</summary>
    void OpenSystemSettings();
}
