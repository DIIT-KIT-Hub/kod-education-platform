using System.Threading.RateLimiting;

namespace ODC.Platform.Security;

/// <summary>
/// The partitions of the modules' rate limits: each counts per person (the signed-in account, else the client's network),
/// so one person never uses up another's.
/// </summary>
public static class PersonRateLimits
{
    /// <summary>
    /// At most a number of requests within a window of time.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <param name="limit">The number of requests.</param>
    /// <param name="window">The window.</param>
    /// <returns>The partition.</returns>
    public static RateLimitPartition<string> Within(HttpContext context, string policy, int limit, TimeSpan window)
        => RateLimitPartition.GetFixedWindowLimiter(KeyOf(context, policy), _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = window });

    /// <summary>
    /// At most a number of requests under way at once; one more is refused, never queued.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <param name="limit">The number of requests.</param>
    /// <returns>The partition.</returns>
    public static RateLimitPartition<string> AtOnce(HttpContext context, string policy, int limit)
        => RateLimitPartition.GetConcurrencyLimiter(KeyOf(context, policy), _ => new ConcurrencyLimiterOptions { PermitLimit = limit, QueueLimit = 0 });

    /// <summary>
    /// The key of a person's partition.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <returns>The key.</returns>
    private static string KeyOf(HttpContext context, string policy)
    {
        ArgumentNullException.ThrowIfNull(context);
        return $"{policy}:{context.User.UserId?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}";
    }
}
