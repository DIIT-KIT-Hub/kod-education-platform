using System.Net;
using System.Net.Sockets;

namespace ODC.Platform.Infrastructure.Net;

/// <summary>
/// Connects the server only to public addresses, wherever it calls a host somebody else named (the signing relay's
/// providers, a webhook's address): a name that resolves (or is made to resolve) to the server's own machine, its
/// private networks, link-local or carrier-grade NAT space would otherwise turn the call into a way into the internal
/// network (SSRF). The check is made on the address actually connected to, after the name was resolved, so a name that
/// changes its answer between checks gains nothing. Every HTTP client that calls such a host takes
/// <see cref="ConnectAsync"/> as its connect callback, without a proxy.
/// </summary>
public static class PublicAddresses
{
    /// <summary>
    /// The global unicast addresses of IPv6: the only ones the Internet routes. Whatever lies outside is never public,
    /// known or not (loopback, unique local, link-local and site-local addresses, multicast, IPv4 in the forms
    /// <c>::a.b.c.d</c> and <c>64:ff9b::a.b.c.d</c>, segment routing), so a network reserved later is refused already.
    /// </summary>
    private static readonly IPNetwork GlobalUnicast = IPNetwork.Parse("2000::/3");

    /// <summary>
    /// Networks that are never public: of IPv4, and of the global unicast space of IPv6 those of protocols (Teredo and
    /// 6to4 carry any IPv4 address inside, a private one too) and of documentation.
    /// </summary>
    private static readonly IPNetwork[] Internal =
    [
        IPNetwork.Parse("0.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("100.64.0.0/10"),
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.0.0.0/24"),
        IPNetwork.Parse("192.0.2.0/24"),
        IPNetwork.Parse("192.88.99.0/24"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("198.18.0.0/15"),
        IPNetwork.Parse("198.51.100.0/24"),
        IPNetwork.Parse("203.0.113.0/24"),
        IPNetwork.Parse("224.0.0.0/3"),
        IPNetwork.Parse("2001::/23"),
        IPNetwork.Parse("2001:db8::/32"),
        IPNetwork.Parse("2002::/16"),
        IPNetwork.Parse("3fff::/20"),
    ];

    /// <summary>
    /// Whether an address is public.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> when the server may connect to it.</returns>
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return (plain.AddressFamily == AddressFamily.InterNetwork || GlobalUnicast.Contains(plain))
            && !Array.Exists(Internal, n => n.Contains(plain));
    }

    /// <summary>
    /// Resolves the host and connects to its first public address (the connect callback of an HTTP client).
    /// </summary>
    /// <param name="context">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connected stream.</returns>
    /// <exception cref="AddressRefusedException">The name has no public address.</exception>
    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        var allowed = addresses.Where(IsPublic).ToList();
        if (allowed.Count == 0)
        {
            throw new AddressRefusedException(context.DnsEndPoint.Host);
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync([.. allowed], context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
