using System.Net;
using System.Net.Sockets;

namespace ODC.Platform.Security;

/// <summary>
/// The key under which limits count the requests of one client: an IPv4 address as it is, an IPv6 address by its /64
/// prefix — one subscriber gets a whole /64 and could otherwise take a fresh address for every attempt.
/// </summary>
public static class ClientAddress
{
    /// <summary>
    /// Builds the key of a client's address.
    /// </summary>
    /// <param name="address">The address (after the trusted proxies), or <see langword="null"/>.</param>
    /// <returns>The key.</returns>
    public static string Key(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        Span<byte> bytes = stackalloc byte[16];
        address.TryWriteBytes(bytes, out _);
        bytes[8..].Clear();
        return new IPAddress(bytes).ToString() + "/64";
    }

    /// <summary>
    /// Builds the key of a client's address written as text.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <returns>The key.</returns>
    public static string Key(string? address) => Key(IPAddress.TryParse(address, out var parsed) ? parsed : null);
}
