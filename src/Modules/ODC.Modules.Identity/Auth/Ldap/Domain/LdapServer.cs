namespace ODC.Modules.Identity.Auth.Ldap.Domain;

/// <summary>
/// Where a directory answers and how the connection is encrypted. Never without TLS: the mode decides the port, so no plain
/// connection can be asked for.
/// </summary>
/// <param name="Host">The DNS name, lower case; the certificate must be issued to it.</param>
/// <param name="UsesStartTls">Whether the connection begins on the port 389 and turns TLS on before anything else is sent;
/// otherwise it is LDAPS on the port 636.</param>
public sealed record LdapServer(string Host, bool UsesStartTls)
{
    /// <summary>The scheme of LDAPS.</summary>
    public const string SecureScheme = "ldaps://";

    /// <summary>The scheme of a connection that turns TLS on by StartTLS.</summary>
    public const string StartTlsScheme = "ldap://";

    /// <summary>
    /// Gets the port.
    /// </summary>
    public int Port => UsesStartTls ? 389 : 636;

    /// <summary>
    /// Gets the address as it is kept.
    /// </summary>
    public string Address => (UsesStartTls ? StartTlsScheme : SecureScheme) + Host;

    /// <summary>
    /// Reads an address: a scheme and an exact DNS name, no port, path or anything else.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The server, or <see langword="null"/> when it is no such address.</returns>
    public static LdapServer? Find(string? address)
    {
        var text = address?.Trim().ToLowerInvariant() ?? string.Empty;
        var usesStartTls = text.StartsWith(StartTlsScheme, StringComparison.Ordinal);
        if (!usesStartTls && !text.StartsWith(SecureScheme, StringComparison.Ordinal))
        {
            return null;
        }

        var host = text[(usesStartTls ? StartTlsScheme : SecureScheme).Length..];
        return IsDnsName(host) ? new LdapServer(host, usesStartTls) : null;
    }

    /// <summary>
    /// Whether a text is an exact DNS name in its ASCII form with a dot in it: no IP address, wildcard or port.
    /// </summary>
    /// <param name="host">The text.</param>
    /// <returns>The result.</returns>
    public static bool IsDnsName(string? host)
        => host is { Length: > 0 and <= 253 }
            && host.Contains('.', StringComparison.Ordinal)
            && !System.Net.IPAddress.TryParse(host, out _)
            && Array.TrueForAll(host.Split('.'), IsLabel);

    /// <summary>
    /// Whether a text is one label of a DNS name.
    /// </summary>
    /// <param name="label">The text.</param>
    /// <returns>The result.</returns>
    private static bool IsLabel(string label)
        => label is { Length: > 0 and <= 63 }
            && label[0] != '-'
            && label[^1] != '-'
            && label.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-');
}
