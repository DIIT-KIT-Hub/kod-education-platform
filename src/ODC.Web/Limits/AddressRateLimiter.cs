using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Platform.Security;

namespace ODC.Web.Limits;

/// <summary>
/// Counts the requests of the client addresses (<see cref="RateLimitOptions.AddressPerSecond"/>,
/// <see cref="RateLimitOptions.AddressBurst"/>): an IPv6 client by its /64, /56 and /48, the wider networks with a larger
/// budget.
/// </summary>
/// <param name="options">The limits.</param>
internal sealed class AddressRateLimiter(IOptions<RateLimitOptions> options) : IDisposable
{
    /// <summary>
    /// The limiters, the client's own network first.
    /// </summary>
    private readonly PartitionedRateLimiter<HttpContext>[] _limiters =
    [
        Limiter(static context => ClientAddress.Key(context.Connection.RemoteIpAddress), 1, options.Value),
        .. ClientAddress.WiderNetworks.Select(network => Limiter(context => ClientAddress.Network(context.Connection.RemoteIpAddress, network.Prefix), network.Factor, options.Value)),
    ];

    /// <summary>
    /// Counts a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The refusal, or <see langword="null"/> when the request may go on.</returns>
    public RateLimitLease? Refuse(HttpContext context)
    {
        foreach (var limiter in _limiters)
        {
            var lease = limiter.AttemptAcquire(context);
            if (!lease.IsAcquired)
            {
                return lease;
            }

            lease.Dispose();
        }

        return null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var limiter in _limiters)
        {
            limiter.Dispose();
        }
    }

    /// <summary>
    /// A limiter of one width of network.
    /// </summary>
    /// <param name="keyOf">The key of a request, or null when it has no network of that width.</param>
    /// <param name="factor">How many times the limit of one client the network may take.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The limiter.</returns>
    private static PartitionedRateLimiter<HttpContext> Limiter(Func<HttpContext, string?> keyOf, int factor, RateLimitOptions limits)
        => PartitionedRateLimiter.Create<HttpContext, string>(context => keyOf(context) is { } key
            ? RateLimitPartition.GetTokenBucketLimiter(key, _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limits.AddressBurst * factor,
                TokensPerPeriod = limits.AddressPerSecond * factor,
                ReplenishmentPeriod = TimeSpan.FromSeconds(1),
            })
            : RateLimitPartition.GetNoLimiter(string.Empty));
}
