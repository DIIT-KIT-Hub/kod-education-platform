using System.Formats.Asn1;
using System.Net.Sockets;
using System.Security.Authentication;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Talks to the directories the operator allows (<see cref="LdapOptions.AllowedHosts"/>, asked before every connection): a
/// connection for each conversation, one deadline for the whole of it. References to other servers are not followed.
/// </summary>
/// <param name="options">The settings.</param>
/// <param name="trust">Which certificates are trusted.</param>
/// <param name="throttle">Keeps repeated lines out of the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class LdapClient(IOptions<LdapOptions> options, LdapTrust trust, LogThrottle throttle, ILogger<LdapClient> logger) : ILdapClient
{
    /// <summary>
    /// Gets where every directory listens instead of its own name and port: the directory of the unit tests, which has neither
    /// a DNS name nor a privileged port. The certificate is still checked against the directory's name.
    /// </summary>
    internal (string Host, int Port)? ListensAt { get; init; }

    /// <inheritdoc />
    public async Task<LdapSearch> FindAsync(LdapServer server, LdapAccount account, LdapQuery query, CancellationToken cancellationToken)
        => await TalkAsync(server, (connection, token) => SearchAsync(connection, account, query, token), cancellationToken) ?? new LdapSearch(LdapStatus.Unavailable, []);

    /// <inheritdoc />
    public async Task<LdapStatus> BindAsync(LdapServer server, LdapAccount account, CancellationToken cancellationToken)
        => (await TalkAsync(server, async (connection, token) => new LdapSearch(StatusOf(await connection.BindAsync(account, token)), []), cancellationToken))?.Status
            ?? LdapStatus.Unavailable;

    /// <summary>
    /// What the result code of a bind says. Only a code about the name or the password is a refusal of them; whatever else a
    /// directory says is its own trouble.
    /// </summary>
    /// <param name="code">The code (RFC 4511, appendix A).</param>
    /// <returns>The status.</returns>
    internal static LdapStatus StatusOf(int code) => code switch
    {
        0 => LdapStatus.Done,

        // constraintViolation (a locked entry of some servers), noSuchObject, invalidDNSyntax, inappropriateAuthentication,
        // invalidCredentials, insufficientAccessRights, unwillingToPerform.
        19 or 32 or 34 or 48 or 49 or 50 or 53 => LdapStatus.Refused,
        _ => LdapStatus.Unavailable,
    };

    /// <summary>
    /// What the result code of a search says.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="found">The people found.</param>
    /// <returns>The status.</returns>
    private static LdapStatus StatusOfSearch(int code, int found) => code switch
    {
        0 => LdapStatus.Done,

        // sizeLimitExceeded: more people than were asked for, so there is no only one.
        4 when found == LdapWire.MaxEntries => LdapStatus.Done,

        // referral, noSuchObject, invalidDNSyntax, insufficientAccessRights.
        10 or 32 or 34 or 50 => LdapStatus.NoBase,
        _ => LdapStatus.Unavailable,
    };

    /// <summary>
    /// Logs a directory that could not be asked: the kind of the failure, never its text, which comes from the other side.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="host">The directory.</param>
    /// <param name="reason">The kind of the failure.</param>
    /// <param name="count">The failures since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The directory {Host} could not be asked: {Reason} ({Count} failures since the last line)")]
    private static partial void LogUnavailable(ILogger logger, string host, string reason, int count);

    /// <summary>
    /// Signs in as the service account and searches.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="account">The service account.</param>
    /// <param name="query">The search.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The people found.</returns>
    private async Task<LdapSearch> SearchAsync(LdapConnection connection, LdapAccount account, LdapQuery query, CancellationToken cancellationToken)
    {
        var status = StatusOf(await connection.BindAsync(account, cancellationToken));
        if (status != LdapStatus.Done)
        {
            return new LdapSearch(status, []);
        }

        var (code, entries) = await connection.SearchAsync(query, Math.Max(1, (int)options.Value.Timeout.TotalSeconds), cancellationToken);
        return new LdapSearch(StatusOfSearch(code, entries.Count), entries);
    }

    /// <summary>
    /// Holds one conversation within the deadline.
    /// </summary>
    /// <param name="server">The directory.</param>
    /// <param name="talk">What is said.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was learned, or <see langword="null"/> when the directory could not be asked.</returns>
    private async Task<LdapSearch?> TalkAsync(LdapServer server, Func<LdapConnection, CancellationToken, Task<LdapSearch>> talk, CancellationToken cancellationToken)
    {
        if (!options.Value.IsAllowedHost(server.Host))
        {
            Report(server, "the host is not in Authentication:Ldap:AllowedHosts");
            return null;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Value.Timeout);
        try
        {
            await using var connection = await LdapConnection.OpenAsync(server, ListensAt ?? (server.Host, server.Port), trust.For(server.Host), deadline.Token);
            var learned = await talk(connection, deadline.Token);
            await connection.CloseAsync(deadline.Token);
            return learned;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Report(server, "no answer in time");
            return null;
        }
        catch (AuthenticationException)
        {
            Report(server, "its certificate is not trusted, or TLS failed");
            return null;
        }
        catch (Exception exception) when (exception is IOException or SocketException or AsnContentException or InvalidDataException)
        {
            Report(server, exception.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Logs a failure, a line a minute at most: anybody at the sign-in page can cause it.
    /// </summary>
    /// <param name="server">The directory.</param>
    /// <param name="reason">The kind of the failure.</param>
    private void Report(LdapServer server, string reason)
    {
        if (throttle.Count("ldap-unavailable") is { } count)
        {
            LogUnavailable(logger, server.Host, reason, count);
        }
    }
}
