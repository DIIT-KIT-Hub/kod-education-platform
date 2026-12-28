using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// The messages one API key sends to the MCP address in a minute on this server (it enforces its share:
/// <see cref="RateLimitShare"/>). The limit of the address (<see cref="IntegrationRateLimitPolicies.Mcp"/>) takes one of them
/// for every request before anything of it is read; a batch takes the rest of its messages here, from the same window, so ten
/// messages cost the same together as one after another.
/// </summary>
internal sealed class McpLimits : IDisposable
{
    /// <summary>
    /// The window.
    /// </summary>
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The most messages of a window.
    /// </summary>
    private readonly int _limit;

    /// <summary>
    /// The messages by the client.
    /// </summary>
    private readonly PartitionedRateLimiter<string> _messages;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpLimits"/> class.
    /// </summary>
    /// <param name="options">The limit.</param>
    /// <param name="organizations">How many servers share it.</param>
    public McpLimits(IOptions<IntegrationRateLimitOptions> options, IOptions<OrganizationOptions> organizations)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(organizations);
        _limit = RateLimitShare.Of(options.Value.Mcp, organizations.Value.Servers);
        _messages = PartitionedRateLimiter.Create<string, string>(client => RateLimitPartition.GetFixedWindowLimiter(
            client,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = _limit, Window = Window }));
    }

    /// <summary>
    /// The limit of the address for a client: every request takes one message of the window.
    /// </summary>
    /// <param name="client">The API key, else the client's address.</param>
    /// <returns>The partition.</returns>
    public RateLimitPartition<string> PartitionOf(string client)
        => RateLimitPartition.Get($"{IntegrationRateLimitPolicies.Mcp}:{client}", _ => new RequestLimiter(_messages, client));

    /// <summary>
    /// Takes the messages of a batch beyond the first one, all of them or none.
    /// </summary>
    /// <param name="key">The API key.</param>
    /// <param name="messages">How many.</param>
    /// <returns>When to try again, or <see langword="null"/> while they are within the limit.</returns>
    public TimeSpan? TakeFurther(Guid key, int messages)
    {
        if (messages > _limit)
        {
            // More than a whole window has: the limiter throws for a number it could never give.
            return Window;
        }

        using var lease = _messages.AttemptAcquire(key.ToString(), messages);
        if (lease.IsAcquired)
        {
            return null;
        }

        return lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? after : Window;
    }

    /// <inheritdoc />
    public void Dispose() => _messages.Dispose();

    /// <summary>
    /// One client's window as the limiter of the address sees it. It keeps nothing itself, so it may be dropped and made again
    /// at any moment: the window stays with <see cref="McpLimits"/>.
    /// </summary>
    /// <param name="messages">The messages by the client.</param>
    /// <param name="client">The client.</param>
    private sealed class RequestLimiter(PartitionedRateLimiter<string> messages, string client) : RateLimiter
    {
        /// <summary>
        /// Gets how long it has been idle: always long enough to be dropped, since nothing is lost with it.
        /// </summary>
        public override TimeSpan? IdleDuration => Window;

        /// <inheritdoc />
        public override RateLimiterStatistics? GetStatistics() => messages.GetStatistics(client);

        /// <inheritdoc />
        protected override RateLimitLease AttemptAcquireCore(int permitCount) => messages.AttemptAcquire(client, permitCount);

        /// <inheritdoc />
        protected override ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
            => messages.AcquireAsync(client, permitCount, cancellationToken);
    }
}
