using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Processing.Core.Security;
using StackExchange.Redis;

namespace ODC.Web.Realtime;

/// <summary>
/// The one connection of this server to the Redis of the live messages (singleton): SignalR sends and receives through it,
/// and the readiness asks it for its state. A Redis that is down at the start stops nothing: the connection goes on trying
/// by itself, and meanwhile the pages learn of changes as they are read again.
/// </summary>
/// <param name="options">The settings.</param>
internal sealed class RedisBackplane(IOptions<RealtimeOptions> options) : IBackplaneConnection, IAsyncDisposable
{
    /// <summary>
    /// The name the connection gives Redis (<c>CLIENT LIST</c>).
    /// </summary>
    private const string ClientName = "odc";

    /// <summary>
    /// Guards the connection being made.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The connection, being made or made.
    /// </summary>
    private Task<IConnectionMultiplexer>? _connection;

    /// <summary>
    /// The authority of Redis' certificate, when the settings name one: read once, with the first connection.
    /// </summary>
    private PinnedAuthority? _authority;

    /// <summary>
    /// Gets the servers of the connection string, host and port only (the rest holds the password).
    /// </summary>
    public string Servers => string.Join(", ", Read(options.Value.Redis).EndPoints.Select(Describe));

    /// <summary>
    /// Connects, once for everybody: a connection that could not be made at all is tried again by the next caller.
    /// </summary>
    /// <returns>The connection; it may still be trying to reach the server.</returns>
    public Task<IConnectionMultiplexer> ConnectAsync()
    {
        lock (_gate)
        {
            if (_connection is null or { IsFaulted: true } or { IsCanceled: true })
            {
                var configuration = Read(options.Value.Redis);
                if (!string.IsNullOrWhiteSpace(options.Value.Redis.CertificateAuthorityPath))
                {
                    _authority ??= PinnedAuthority.Load(options.Value.Redis.CertificateAuthorityPath);
                    configuration.CheckCertificateRevocation = false;
                    configuration.CertificateValidation += TrustOnly(_authority);
                }

                _connection = OpenAsync(configuration);
            }

            return _connection;
        }
    }

    /// <inheritdoc />
    public async Task<bool> IsConnectedAsync(CancellationToken cancellationToken)
    {
        var connection = await ConnectAsync().WaitAsync(cancellationToken);
        return connection.IsConnected;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Task<IConnectionMultiplexer>? connection;
        lock (_gate)
        {
            connection = _connection;
        }

        if (connection is { IsCompletedSuccessfully: true })
        {
            await (await connection).DisposeAsync();
        }

        _authority?.Dispose();
    }

    /// <summary>
    /// The check of Redis' certificate when the settings name its authority: the name must match, and the chain must end
    /// in that authority alone. What the system's store holds decides nothing, so an authority added to it (or missing
    /// from it) changes no answer.
    /// </summary>
    /// <param name="authority">The authority.</param>
    /// <returns>The check.</returns>
    internal static RemoteCertificateValidationCallback TrustOnly(PinnedAuthority authority)
        => (_, certificate, _, errors) =>
        {
            if (certificate is null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != SslPolicyErrors.None)
            {
                return false;
            }

            using var presented = X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
            return authority.HasIssued(presented, PinnedAuthority.ServerUsage);
        };

    /// <summary>
    /// Reads the settings of the connection.
    /// </summary>
    /// <param name="redis">The settings.</param>
    /// <returns>What StackExchange.Redis connects by.</returns>
    internal static ConfigurationOptions Read(RedisBackplaneOptions redis)
    {
        var configuration = ConfigurationOptions.Parse(redis.ConnectionString ?? string.Empty);
        configuration.AbortOnConnectFail = false;
        configuration.ClientName = ClientName;
        configuration.ChannelPrefix = RedisChannel.Literal(redis.ChannelPrefix);
        return configuration;
    }

    /// <summary>
    /// Opens the connection.
    /// </summary>
    /// <param name="configuration">What to connect by.</param>
    /// <returns>The connection.</returns>
    private static async Task<IConnectionMultiplexer> OpenAsync(ConfigurationOptions configuration)
        => await ConnectionMultiplexer.ConnectAsync(configuration);

    /// <summary>
    /// Describes a server for the log.
    /// </summary>
    /// <param name="endpoint">The server.</param>
    /// <returns>Its host and port (the host alone when the string names no port).</returns>
    private static string Describe(EndPoint endpoint) => endpoint switch
    {
        DnsEndPoint { Port: 0 } dns => dns.Host,
        DnsEndPoint dns => $"{dns.Host}:{dns.Port}",
        IPEndPoint { Port: 0 } ip => ip.Address.ToString(),
        _ => endpoint.ToString() ?? string.Empty,
    };
}
