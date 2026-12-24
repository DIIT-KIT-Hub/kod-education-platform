using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ODC.Modules.Notifications.Push.Domain;

namespace ODC.Modules.Notifications.Push.Services;

/// <summary>
/// The address of a browser at its push service, checked as it is given and again before every message: a browser names it, so
/// without the list of hosts anybody could have the server call whatever they like.
/// </summary>
internal static class PushAddress
{
    /// <summary>
    /// Reads an address.
    /// </summary>
    /// <param name="endpoint">The address as the browser gave it.</param>
    /// <param name="hosts">The allowed hosts, <c>*.</c> for every host under one.</param>
    /// <returns>The address, or <see langword="null"/> for one the server does not call.</returns>
    public static Uri? Find(string? endpoint, IReadOnlyCollection<string> hosts)
    {
        ArgumentNullException.ThrowIfNull(hosts);
        if (endpoint is null or { Length: > PushSubscription.EndpointMaxLength }
            || endpoint.Any(static c => !char.IsAscii(c) || char.IsControl(c) || c == ' ')
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var isPlain = uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
        return isPlain && hosts.Any(host => Matches(uri.IdnHost, host)) ? uri : null;
    }

    /// <summary>
    /// What a browser recognizes its own subscription by, without the server telling the address again.
    /// </summary>
    /// <param name="endpoint">The address.</param>
    /// <returns>Its SHA-256 in base64url.</returns>
    public static string FingerprintOf(string endpoint) => Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));

    /// <summary>
    /// Whether a host is one of the list's entry.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="allowed">The entry.</param>
    /// <returns>The result.</returns>
    private static bool Matches(string host, string allowed)
        => allowed.StartsWith("*.", StringComparison.Ordinal)
            ? host.Length > allowed.Length - 1 && host.EndsWith(allowed[1..], StringComparison.OrdinalIgnoreCase)
            : host.Equals(allowed, StringComparison.OrdinalIgnoreCase);
}
