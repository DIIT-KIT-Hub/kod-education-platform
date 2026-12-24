using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The limits of the keys on this server, on top of the general ones: the requests of one key and the refused keys of one
/// address, a minute each (a server enforces its share: <see cref="RateLimitShare"/>).
/// </summary>
internal sealed class ApiKeyLimits : IDisposable
{
    /// <summary>
    /// The window of both limits.
    /// </summary>
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The requests by the key.
    /// </summary>
    private readonly PartitionedRateLimiter<Guid> _requests;

    /// <summary>
    /// The refused keys by the client's address.
    /// </summary>
    private readonly PartitionedRateLimiter<string> _failures;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiKeyLimits"/> class.
    /// </summary>
    /// <param name="options">The limits.</param>
    /// <param name="organizations">How many servers share them.</param>
    public ApiKeyLimits(IOptions<ApiKeyOptions> options, IOptions<OrganizationOptions> organizations)
    {
        var requests = RateLimitShare.Of(options.Value.RequestsPerMinute, organizations.Value.Servers);
        var failures = RateLimitShare.Of(options.Value.FailuresPerMinute, organizations.Value.Servers);
        _requests = PartitionedRateLimiter.Create<Guid, Guid>(key => RateLimitPartition.GetFixedWindowLimiter(key, _ => Limit(requests)));
        _failures = PartitionedRateLimiter.Create<string, string>(address => RateLimitPartition.GetFixedWindowLimiter(address, _ => Limit(failures)));
    }

    /// <summary>
    /// Counts a request of a key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>When to try again, or <see langword="null"/> while the key is within its limit.</returns>
    public TimeSpan? CountRequest(Guid key)
    {
        using var lease = _requests.AttemptAcquire(key);
        return WaitOf(lease);
    }

    /// <summary>
    /// Counts a refused key.
    /// </summary>
    /// <param name="address">The client's address.</param>
    /// <returns>When to try again, or <see langword="null"/> while the address is within its limit.</returns>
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
    /// <returns>The time, or <see langword="null"/> for an acquired one.</returns>
    private static TimeSpan? WaitOf(RateLimitLease lease)
    {
        if (lease.IsAcquired)
        {
            return null;
        }

        return lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
    }
}
