using System.Net;
using System.Net.Sockets;

namespace ODC.Platform.Security;

/// <summary>
/// The keys under which limits count the requests of one client: an IPv4 address as it is, an IPv6 address by its /64
/// prefix — one subscriber gets a whole /64 and could otherwise take a fresh address for every attempt. A subscriber often
/// gets more: a /56 or a /48 (RIPE-690), which is 256 or 65 536 networks of /64, so a limit counts the wider networks of an
/// IPv6 address too (<see cref="WiderNetworks"/>), each with a budget some times larger (audit RATE-09).
/// </summary>
public static class ClientAddress
{
    /// <summary>
    /// The network whose addresses are one client.
    /// </summary>
    private const int ClientPrefix = 64;

    /// <summary>
    /// The largest network one subscriber is given (RIPE-690).
    /// </summary>
    private const int SitePrefix = 48;

    /// <summary>
    /// Gets the wider networks of an IPv6 client a limit counts besides its /64, and how many times the limit of one client
    /// each may take: neighbours of one provider still have room, a subscriber who changes networks does not.
    /// </summary>
    public static IReadOnlyList<(int Prefix, int Factor)> WiderNetworks { get; } = [(56, 3), (SitePrefix, 10)];

    /// <summary>
    /// Builds the key of a client's address.
    /// </summary>
    /// <param name="address">The address (after the trusted proxies), or <see langword="null"/>.</param>
    /// <returns>The key.</returns>
    public static string Key(IPAddress? address)
        => Network(address, ClientPrefix) ?? Plain(address)?.ToString() ?? "unknown";

    /// <summary>
    /// Builds the key of a client's address written as text.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <returns>The key.</returns>
    public static string Key(string? address) => Key(Parse(address));

    /// <summary>
    /// Builds the key of the subscriber behind an address: an IPv4 address as it is, an IPv6 address by its /48, the most one
    /// subscriber is given. For a budget whose ceiling a few networks of one subscriber would reach.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <returns>The key.</returns>
    public static string SubscriberKey(string? address) => Network(Parse(address), SitePrefix) ?? Key(address);

    /// <summary>
    /// Builds the key of the network an IPv6 address belongs to.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <param name="prefix">The length of the network's prefix in bits (a multiple of 8).</param>
    /// <returns>The key, or <see langword="null"/> for an address that is not IPv6 (it has no wider network to count).</returns>
    public static string? Network(IPAddress? address, int prefix)
    {
        if (Plain(address) is not { AddressFamily: AddressFamily.InterNetworkV6 } plain)
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[16];
        plain.TryWriteBytes(bytes, out _);
        bytes[(prefix / 8)..].Clear();
        return $"{new IPAddress(bytes)}/{prefix}";
    }

    /// <summary>
    /// The keys a client is counted under, from its own to the widest network, with how many times the limit each may take.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <returns>The keys; one for an address that is not IPv6.</returns>
    public static IReadOnlyList<(string Key, int Factor)> Keys(string? address)
    {
        var parsed = Parse(address);
        List<(string Key, int Factor)> keys = [(Key(parsed), 1)];
        foreach (var (prefix, factor) in WiderNetworks)
        {
            if (Network(parsed, prefix) is { } network)
            {
                keys.Add((network, factor));
            }
        }

        return keys;
    }

    /// <summary>
    /// Reads an address written as text.
    /// </summary>
    /// <param name="address">The text, or <see langword="null"/>.</param>
    /// <returns>The address, or <see langword="null"/> when it is none.</returns>
    private static IPAddress? Parse(string? address) => IPAddress.TryParse(address, out var parsed) ? parsed : null;

    /// <summary>
    /// The address without the IPv6 form of an IPv4 one.
    /// </summary>
    /// <param name="address">The address, or <see langword="null"/>.</param>
    /// <returns>The address.</returns>
    private static IPAddress? Plain(IPAddress? address) => address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;

    /// <summary>
    /// Whether two addresses certainly belong to different networks: both are known, of the same IP version and have
    /// different keys. A client of a network with both versions uses either, so an IPv4 and an IPv6 address tell nothing.
    /// </summary>
    /// <param name="first">An address.</param>
    /// <param name="second">Another address.</param>
    /// <returns>The result.</returns>
    public static bool AreDifferentNetworks(string? first, string? second)
    {
        if (!IPAddress.TryParse(first, out var one) || !IPAddress.TryParse(second, out var other))
        {
            return false;
        }

        one = one.IsIPv4MappedToIPv6 ? one.MapToIPv4() : one;
        other = other.IsIPv4MappedToIPv6 ? other.MapToIPv4() : other;
        return one.AddressFamily == other.AddressFamily && Key(one) != Key(other);
    }
}
