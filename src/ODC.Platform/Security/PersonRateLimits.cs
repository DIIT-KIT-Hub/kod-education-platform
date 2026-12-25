using System.Threading.RateLimiting;

namespace ODC.Platform.Security;

/// <summary>
/// The partitions of the modules' rate limits: each counts per person (the signed-in account, else the invitation of
/// somebody who signs without one or the provisioning connection of an organization's own system, else the client's network),
/// so one person never uses up another's. The limits over time are the cabinet's, and each server enforces its share of them
/// (<see cref="RateLimitShare"/>); the requests under way at once are counted by each server alone.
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
        => RateLimitPartition.GetFixedWindowLimiter(KeyOf(context, policy), _ => new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(context, limit), Window = window });

    /// <summary>
    /// At most a number of requests within a window of time and within a longer one: a burst and a steady stream have limits
    /// of their own.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <param name="burst">The number of requests within the short window, and that window.</param>
    /// <param name="total">The number of requests within the long window, and that window.</param>
    /// <returns>The partition.</returns>
    public static RateLimitPartition<string> Within(HttpContext context, string policy, (int Limit, TimeSpan Window) burst, (int Limit, TimeSpan Window) total)
        => RateLimitPartition.Get(KeyOf(context, policy), _ => RateLimiter.CreateChained(WindowOf(context, burst), WindowOf(context, total)));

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
    /// A window of a chain. It keeps no timer of its own (the partitions replenish the whole chain): a chain that goes away
    /// does not dispose its parts.
    /// </summary>
    /// <param name="context">The request the chain is made for.</param>
    /// <param name="limit">The number of requests and the window.</param>
    /// <returns>The limiter.</returns>
    private static FixedWindowRateLimiter WindowOf(HttpContext context, (int Limit, TimeSpan Window) limit)
        => new(new FixedWindowRateLimiterOptions { PermitLimit = RateLimitShare.Of(context, limit.Limit), Window = limit.Window, AutoReplenishment = false });

    /// <summary>
    /// The key of a person's partition.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="policy">The name of the policy.</param>
    /// <returns>The key.</returns>
    private static string KeyOf(HttpContext context, string policy)
    {
        ArgumentNullException.ThrowIfNull(context);
        return $"{policy}:{(context.User.UserId ?? context.User.ExternalInvitationId ?? context.User.ScimConnectionId)?.ToString() ?? ClientAddress.Key(context.Connection.RemoteIpAddress)}";
    }
}
