namespace Mindweave.Core.Models;

/// <summary>
/// How long a provider that is asked to keep the start of a request keeps it (requirements §10.11.4, item 3): the setting of a
/// Messages connection. One hour is the default (owner, 2026-11-26); off sends no cache points.
/// </summary>
public enum CacheLifetime
{
    OneHour,
    FiveMinutes,
    Off,
}
