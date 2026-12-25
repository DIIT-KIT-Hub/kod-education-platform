using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Scim.Connections.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// The limits of the connections on this server, on top of the general ones: the requests of one connection and the refused
/// tokens of one address, a minute each (a server enforces its share: <see cref="RateLimitShare"/>).
/// </summary>
internal sealed class ScimLimits : IDisposable
{
    /// <summary>The window of both limits.</summary>
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>The requests by the connection.</summary>
    private readonly PartitionedRateLimiter<Guid> _requests;

    /// <summary>The refused tokens by the client's address.</summary>
    private readonly PartitionedRateLimiter<string> _failures;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScimLimits"/> class.
    /// </summary>
    /// <param name="options">The limits of the connections.</param>
    /// <param name="organizations">How many servers share them.</param>
    public ScimLimits(IOptions<ScimOptions> options, IOptions<OrganizationOptions> organizations)
    {
        var requests = RateLimitShare.Of(options.Value.RequestsPerMinute, organizations.Value.Servers);
        var failures = RateLimitShare.Of(options.Value.FailuresPerMinute, organizations.Value.Servers);
        _requests = PartitionedRateLimiter.Create<Guid, Guid>(connection => RateLimitPartition.GetFixedWindowLimiter(connection, _ => Limit(requests)));
        _failures = PartitionedRateLimiter.Create<string, string>(address => RateLimitPartition.GetFixedWindowLimiter(address, _ => Limit(failures)));
    }

    /// <summary>
    /// Counts a request of a connection.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>How long to wait when it is one too many, else <see langword="null"/>.</returns>
    public TimeSpan? CountRequest(Guid connection)
    {
        using var lease = _requests.AttemptAcquire(connection);
        return WaitOf(lease);
    }

    /// <summary>
    /// Counts a refused token.
    /// </summary>
    /// <param name="address">The client's address.</param>
    /// <returns>How long to wait when it is one too many, else <see langword="null"/>.</returns>
    public TimeSpan? CountFailure(IPAddress? address)
    {
        using var lease = _failures.AttemptAcquire(ClientAddress.Key(address));
        return WaitOf(lease);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _requests.Dispose();
        _failures.Dispose();
    }

    /// <summary>
    /// The settings of one window.
    /// </summary>
    /// <param name="permits">How many it lets through.</param>
    /// <returns>The settings.</returns>
    private static FixedWindowRateLimiterOptions Limit(int permits) => new() { PermitLimit = permits, Window = Window };

    /// <summary>
    /// When to try again after a refused lease.
    /// </summary>
    /// <param name="lease">The lease.</param>
    /// <returns>The pause, or <see langword="null"/> for a lease that was given.</returns>
    private static TimeSpan? WaitOf(RateLimitLease lease)
    {
        if (lease.IsAcquired)
        {
            return null;
        }

        return lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
    }
}
