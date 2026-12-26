using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Slows down password guessing from one source without locking anybody out from afar. Attempts are counted per typed
/// address (the key of <see cref="ODC.Platform.Infrastructure.Identity.Guards.SignInGuardStore.AddressKey"/>: Identity's
/// normalization) and client (an IPv6 client by its /64): after <see cref="SignInThrottleOptions.FreeFailures"/> that source
/// waits, twice as long after every further failure, up to <see cref="SignInThrottleOptions.MaxDelay"/> — the owner signing in
/// from elsewhere is not affected. The wider networks of an IPv6 client count the same attempts with some times more free
/// ones (<see cref="ClientAddress.WiderNetworks"/>, audit RATE-09): one subscriber changes /64 networks at will. The account as a whole is guarded in the database
/// (<see cref="ODC.Platform.Infrastructure.Identity.Guards.SignInGuardStore"/>).
/// </summary>
/// <remarks>
/// <para>
/// An attempt is reserved before its password is hashed, under the same lock that checks the wait
/// (<see cref="TryReserve"/>, review R1-T01): parallel requests of one source can never pass the free failures together.
/// The right password takes the source's failures back (<see cref="Release"/>).
/// </para>
/// <para>
/// The counters live in the memory of this server, so each server allows its share of the free failures
/// (<see cref="RateLimitShare"/>: 5 are 3 on each of two servers and 2 on each of three; <see cref="ShareOf"/>), or a source
/// had all of them on every server. What the share costs: a person the balancer keeps on one server waits after its share,
/// not after the whole number. The share is therefore never below <see cref="LeastFree"/>, since the wait begins with the
/// failure that reaches it: with one, the first mistyped password would already wait. So many servers together allow
/// somewhat more than the setting (two each), and a source that waits on one of them may still try another. The shared
/// guard of the address in the database bounds both: it counts the failures of every server together and is not divided. A
/// known device never meets this wait.
/// </para>
/// <para>
/// There are at most <see cref="SignInThrottleOptions.MaxSources"/> of them (review R1-N03): a full map drops the forgotten ones
/// and, when that leaves less than a tenth of the bound free, the counters whose wait ends first until a tenth is free
/// (review R1-Q05) — never more than the bound, whatever the load. A clean-up (a pass over the map and a sort) runs only
/// when the map is full and always leaves a tenth of the bound for the insertions after it, so each insertion costs
/// O(log n) amortized.
/// </para>
/// </remarks>
/// <param name="options">The limits.</param>
/// <param name="organizations">How many servers sign people in and share them.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignInThrottle(IOptions<SignInThrottleOptions> options, IOptions<OrganizationOptions> organizations, TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a source that has to wait.
    /// </summary>
    public const string WaitCode = "sign_in_delayed";

    /// <summary>
    /// The fewest free failures a server's share leaves a source (fewer only when the setting itself asks for fewer): one
    /// mistyped password and a second try without a wait.
    /// </summary>
    internal const int LeastFree = 2;

    /// <summary>
    /// Guards the counters.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The failures per typed address and client.
    /// </summary>
    private readonly Dictionary<string, Counter> _sources = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the number of counters kept (for the tests of the bound).
    /// </summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _sources.Count;
            }
        }
    }

    /// <summary>
    /// Gets the limits.
    /// </summary>
    private SignInThrottleOptions Limits => options.Value;

    /// <summary>
    /// The answer to a source that has to wait.
    /// </summary>
    /// <param name="wait">The time left.</param>
    /// <returns>The error.</returns>
    public static Error Delayed(TimeSpan wait)
        => new(WaitCode, Texts.T("Забагато невдалих спроб входу. Спробуйте знову через {0} с.", (int)Math.Ceiling(wait.TotalSeconds)), ErrorType.TooManyRequests) { RetryAfter = wait };

    /// <summary>
    /// Reserves an attempt of a source: refused while it waits, otherwise counted as a failure at once (so the next
    /// parallel attempt already sees it); the wait starts with the attempt that reaches the free failures.
    /// </summary>
    /// <param name="addressKey">The key of the typed address.</param>
    /// <param name="source">The client's address.</param>
    /// <param name="wait">The time left when refused.</param>
    /// <returns><see langword="true"/> when the attempt may go on.</returns>
    public bool TryReserve(string addressKey, string? source, out TimeSpan wait)
    {
        var now = timeProvider.GetUtcNow();
        var limits = Limits;
        wait = TimeSpan.Zero;
        lock (_gate)
        {
            var counted = new List<(string Key, int Free, int Failures)>();
            foreach (var (network, factor) in ClientAddress.Keys(source))
            {
                var key = SourceKey(addressKey, network);
                var known = _sources.TryGetValue(key, out var counter) && counter.Expires > now;
                if (known && counter.Until - now > wait)
                {
                    wait = counter.Until - now;
                }

                counted.Add((key, ShareOf(limits.FreeFailures, factor, organizations.Value.Issuers()), (known ? counter.Failures : 0) + 1));
            }

            // One network that waits refuses the attempt, and then none of them counts it.
            if (wait > TimeSpan.Zero)
            {
                return false;
            }

            foreach (var (key, free, failures) in counted)
            {
                var until = failures < free ? now : now + Backoff.Doubling(limits.FirstDelay, failures - free, limits.MaxDelay);
                if (!_sources.ContainsKey(key))
                {
                    MakeRoom(now);
                }

                _sources[key] = new Counter(failures, until, until + limits.SourceWindow);
            }

            return true;
        }
    }

    /// <summary>
    /// Forgets a source's failures after the right password: all of its own, and as many of the wider networks', where
    /// others may have failed too.
    /// </summary>
    /// <param name="addressKey">The key of the typed address.</param>
    /// <param name="source">The client's address.</param>
    public void Release(string addressKey, string? source)
    {
        var keys = ClientAddress.Keys(source);
        lock (_gate)
        {
            if (!_sources.Remove(SourceKey(addressKey, keys[0].Key), out var own))
            {
                return;
            }

            foreach (var (network, _) in keys.Skip(1))
            {
                var key = SourceKey(addressKey, network);
                if (!_sources.TryGetValue(key, out var counter))
                {
                    continue;
                }

                if (counter.Failures > own.Failures)
                {
                    // The wait began with this attempt at the latest, and it turned out right.
                    _sources[key] = counter with { Failures = counter.Failures - own.Failures, Until = timeProvider.GetUtcNow() };
                }
                else
                {
                    _sources.Remove(key);
                }
            }
        }
    }

    /// <summary>
    /// The free failures one server allows a source. The share is taken of the network's own number, after its multiple, so
    /// the rounding adds at most one failure a server to a wide network too.
    /// </summary>
    /// <param name="freeFailures">The free failures of the cabinet.</param>
    /// <param name="factor">How many times as many the network has (<see cref="ClientAddress.Keys"/>).</param>
    /// <param name="servers">The servers that sign people in.</param>
    /// <returns>The free failures, at least 1.</returns>
    internal static int ShareOf(int freeFailures, int factor, int servers)
        => Math.Max(RateLimitShare.Of(freeFailures * factor, servers), Math.Min(LeastFree, freeFailures));

    /// <summary>
    /// Builds the key of a source.
    /// </summary>
    /// <param name="addressKey">The key of the typed address.</param>
    /// <param name="network">The key of the client's network.</param>
    /// <returns>The key.</returns>
    private static string SourceKey(string addressKey, string network) => addressKey + "|" + network;

    /// <summary>
    /// Keeps the map below its bound before a new counter goes in: when it is full, the forgotten counters go first, then,
    /// while less than a tenth of the bound is free, those whose wait ends first (their failures would only lengthen a
    /// later wait; the shared guard still counts them), so the next clean-up comes a tenth of the bound later.
    /// </summary>
    /// <param name="now">The current moment.</param>
    private void MakeRoom(DateTimeOffset now)
    {
        var bound = Limits.MaxSources;
        if (_sources.Count < bound)
        {
            return;
        }

        foreach (var key in _sources.Where(p => p.Value.Expires <= now).Select(static p => p.Key).ToList())
        {
            _sources.Remove(key);
        }

        var keep = bound - Math.Max(1, bound / 10);
        if (_sources.Count <= keep)
        {
            return;
        }

        var excess = _sources.Count - keep;
        foreach (var key in _sources.OrderBy(static p => p.Value.Until).Take(excess).Select(static p => p.Key).ToList())
        {
            _sources.Remove(key);
        }
    }

    /// <summary>
    /// The failures of one source.
    /// </summary>
    /// <param name="Failures">The failures.</param>
    /// <param name="Until">The end of the wait.</param>
    /// <param name="Expires">When the counter is forgotten.</param>
    private readonly record struct Counter(int Failures, DateTimeOffset Until, DateTimeOffset Expires);
}
