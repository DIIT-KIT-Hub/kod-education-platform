using System.Net;
using Npgsql;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The channel to PostgreSQL (audit finding DB-02): a server on another machine must be reached over TLS with its
/// certificate and name verified (<c>SSL Mode=VerifyFull</c>). Npgsql's own default (<c>Prefer</c>) takes whatever the
/// other side offers, no TLS at all included, and <c>Require</c> believes any certificate, so anybody on the way reads the
/// passwords' exchange, the documents' data and the keys. A Unix socket and the machine's own loopback need none. The
/// PostgreSQL tools get the same rules through libpq's variables (<see cref="ToolEnvironment"/>, DB-07).
/// </summary>
public static class DatabaseTransport
{
    /// <summary>
    /// The variable that names the root certificate for Npgsql and libpq alike when the connection string names none.
    /// </summary>
    private const string RootCertificateVariable = "PGSSLROOTCERT";

    /// <summary>
    /// Why a connection string must not be used outside Development.
    /// </summary>
    /// <param name="setting">The setting (for the message, which never carries the connection string).</param>
    /// <param name="connectionString">The connection string; none: nothing to refuse.</param>
    /// <returns>The reason, or <see langword="null"/> when the channel will do.</returns>
    public static string? RefusalOf(string setting, string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return null;
        }

        NpgsqlConnectionStringBuilder connection;
        try
        {
            connection = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or InvalidCastException or OverflowException)
        {
            return $"{setting} is no connection string of PostgreSQL ({exception.GetType().Name}).";
        }

        return connection.SslMode == SslMode.VerifyFull || IsLocal(connection.Host)
            ? null
            : $"{setting} reaches PostgreSQL on another machine without verifying it (SSL Mode={connection.SslMode}): add \"SSL Mode=VerifyFull;Root Certificate=<the CA's file>\" to it (docs/DEPLOYMENT.md). Only a Unix socket and this machine's own address go without.";
    }

    /// <summary>
    /// Whether every host of a connection string is this machine: a Unix domain socket (a path, or an abstract name after
    /// <c>@</c>), <c>localhost</c> or a loopback address.
    /// </summary>
    /// <param name="hosts">The host, or several separated by commas, each with its port or without.</param>
    /// <returns>The result.</returns>
    internal static bool IsLocal(string? hosts)
        => (hosts ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(static host =>
            host[0] == '@'
            || Path.IsPathRooted(host)
            || NameOf(host).Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(NameOf(host), out var address) && IPAddress.IsLoopback(address)));

    /// <summary>
    /// The variables that make <c>pg_dump</c> and <c>pg_restore</c> protect their connection exactly as the cabinet
    /// protects its own: the mode, the root certificate — of the connection string, else of <c>PGSSLROOTCERT</c>, which
    /// Npgsql reads too, else with <c>verify-full</c> the system's store, as Npgsql does (libpq would look for a file in
    /// the home folder and fail) —, the client certificate, channel binding and, only when the connection asks for it, the
    /// direct start of TLS (PostgreSQL 17+; an older libpq does not know the variable and ignores it).
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="variable">Reads a variable of the server's environment.</param>
    /// <returns>The variables.</returns>
    internal static Dictionary<string, string> ToolEnvironment(NpgsqlConnectionStringBuilder connection, Func<string, string?> variable)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(variable);
        Dictionary<string, string> environment = new(StringComparer.Ordinal)
        {
            ["PGSSLMODE"] = connection.SslMode switch
            {
                SslMode.Disable => "disable",
                SslMode.Allow => "allow",
                SslMode.Require => "require",
                SslMode.VerifyCA => "verify-ca",
                SslMode.VerifyFull => "verify-full",
                _ => "prefer",
            },
            ["PGCHANNELBINDING"] = connection.ChannelBinding switch
            {
                ChannelBinding.Disable => "disable",
                ChannelBinding.Require => "require",
                _ => "prefer",
            },
        };
        Add(RootCertificateVariable, connection.RootCertificate, connection.SslMode == SslMode.VerifyFull ? "system" : null);
        Add("PGSSLCERT", connection.SslCertificate, null);
        Add("PGSSLKEY", connection.SslKey, null);
        if (connection.SslNegotiation == SslNegotiation.Direct)
        {
            environment["PGSSLNEGOTIATION"] = "direct";
        }

        return environment;

        void Add(string name, string? value, string? fallback)
        {
            if (new[] { value, variable(name), fallback }.FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v)) is { } chosen)
            {
                environment[name] = chosen;
            }
        }
    }

    /// <summary>
    /// A host without its port.
    /// </summary>
    /// <param name="host">The host: a name, an IPv4 address or an IPv6 one (in brackets when a port follows).</param>
    /// <returns>The name or address.</returns>
    private static string NameOf(string host)
    {
        if (host[0] == '[')
        {
            return host[1..Math.Max(1, host.IndexOf(']', StringComparison.Ordinal))];
        }

        var colon = host.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 && host.IndexOf(':', colon + 1) < 0 ? host[..colon] : host;
    }
}
