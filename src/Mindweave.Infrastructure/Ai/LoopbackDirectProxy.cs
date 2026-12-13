using System.Net;

namespace Mindweave.Infrastructure.Ai;

/// <summary>
/// The proxy the environment names, except for this machine: a model server on this machine is always reached directly, so
/// its key and the questions never go to a proxy (requirements §10.11.2, health check P3-5). The MCP connector decides a tool
/// server's proxy with the same check (P6-2).
/// A <c>no_proxy</c> list is not enough: it is matched by spelling, and an IPv6 loopback address in it is not honoured.
/// </summary>
internal sealed class LoopbackDirectProxy(IWebProxy inner) : IWebProxy
{
    public ICredentials? Credentials
    {
        get => inner.Credentials;
        set => inner.Credentials = value;
    }

    public Uri? GetProxy(Uri destination) => IsLoopback(destination) ? null : inner.GetProxy(destination);

    public bool IsBypassed(Uri host) => IsLoopback(host) || inner.IsBypassed(host);

    internal static bool IsLoopback(Uri url) =>
        url.IsLoopback || (IPAddress.TryParse(url.Host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));
}
