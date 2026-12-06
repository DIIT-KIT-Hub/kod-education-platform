using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Slows down password guessing without letting anyone lock an account out from afar. Wrong passwords are counted per
/// typed address and client (an IPv6 client by its /64): after <see cref="FreeFailures"/> that source waits, twice as long
/// after every further failure, up to <see cref="MaxDelay"/> — the owner signing in from elsewhere is not affected. Only a
/// guess from everywhere (<see cref="AccountLockThreshold"/> failures of one account within an hour, whatever the source)
/// locks the account for <see cref="AccountLockout"/>, and so does every further failure while the guessing goes on: the
/// hour is counted again from each of them, so a guesser gets one try per lockout, never a fresh allowance.
/// </summary>
/// <remarks>The counters live in the memory of this server (one instance; several need a shared store), at most
/// <see cref="MaxCounters"/> of them: expired ones are dropped at most once a minute, then the sources that no longer
/// wait.</remarks>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignInThrottle(TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of a source that has to wait.
    /// </summary>
    public const string WaitCode = "sign_in_delayed";

    /// <summary>
    /// The wrong passwords of one source answered without a wait.
    /// </summary>
    public const int FreeFailures = 5;

    /// <summary>
    /// The wrong passwords of one account within an hour, from any source, that lock it.
    /// </summary>
    public const int AccountLockThreshold = 30;

    /// <summary>
    /// The counters kept before the ones that no longer matter are dropped.
    /// </summary>
    public const int MaxCounters = 100_000;

    /// <summary>
    /// How long a guess from everywhere locks the account.
    /// </summary>
    public static readonly TimeSpan AccountLockout = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The longest wait of one source.
    /// </summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The counters at which expired ones are looked for.
    /// </summary>
    private const int PruneFrom = 10_000;

    /// <summary>
    /// The first wait after the free failures.
    /// </summary>
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a source's failures are remembered after its last wait.
    /// </summary>
    private static readonly TimeSpan SourceWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The window of an account's failures.
    /// </summary>
    private static readonly TimeSpan AccountWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// The shortest time between two looks for expired counters.
    /// </summary>
    private static readonly TimeSpan PrunePeriod = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Guards the counters.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The failures per typed address and client.
    /// </summary>
    private readonly Dictionary<string, Counter> _sources = new(StringComparer.Ordinal);

    /// <summary>
    /// The failures per typed address from any client.
    /// </summary>
    private readonly Dictionary<string, Counter> _accounts = new(StringComparer.Ordinal);

    /// <summary>
    /// When expired counters were last looked for.
    /// </summary>
    private DateTimeOffset _prunedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// The answer to a source that has to wait.
    /// </summary>
    /// <param name="wait">The time left.</param>
    /// <returns>The error.</returns>
    public static Error Delayed(TimeSpan wait)
        => new(WaitCode, Texts.T("Забагато невдалих спроб входу. Спробуйте знову через {0} с.", (int)Math.Ceiling(wait.TotalSeconds)), ErrorType.TooManyRequests);

    /// <summary>
    /// Gets how long a source still has to wait.
    /// </summary>
    /// <param name="email">The typed address.</param>
    /// <param name="source">The client's address.</param>
    /// <returns>The time left, or <see langword="null"/> when it may try now.</returns>
    public TimeSpan? Wait(string email, string? source)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            return _sources.TryGetValue(SourceKey(email, source), out var counter) && counter.Until > now ? counter.Until - now : null;
        }
    }

    /// <summary>
    /// Counts a wrong password (or an unknown address: the answer must not tell them apart).
    /// </summary>
    /// <param name="email">The typed address.</param>
    /// <param name="source">The client's address.</param>
    /// <returns><see langword="true"/> when the account's failures from everywhere reached the lock threshold (this one or
    /// a later one: each locks it again).</returns>
    public bool RecordPasswordFailure(string email, string? source)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            Prune(now);
            var key = SourceKey(email, source);
            var failures = (_sources.TryGetValue(key, out var known) && known.Expires > now ? known.Failures : 0) + 1;
            var until = failures < FreeFailures
                ? now
                : now + TimeSpan.FromTicks(Math.Min(MaxDelay.Ticks, FirstDelay.Ticks << Math.Min(failures - FreeFailures, 10)));
            _sources[key] = new Counter(failures, until, (until > now ? until : now) + SourceWindow);

            var account = Normalize(email);
            var counting = _accounts.TryGetValue(account, out var counted) && counted.Expires > now;
            var total = (counting ? counted.Failures : 0) + 1;
            var locks = total >= AccountLockThreshold;

            // While the guessing goes on, the account's hour starts again with every failure past the threshold.
            _accounts[account] = new Counter(total, now, counting && !locks ? counted.Expires : now + AccountWindow);
            return locks;
        }
    }

    /// <summary>
    /// Forgets a source's failures after the right password.
    /// </summary>
    /// <param name="email">The typed address.</param>
    /// <param name="source">The client's address.</param>
    public void Forget(string email, string? source)
    {
        lock (_gate)
        {
            _sources.Remove(SourceKey(email, source));
        }
    }

    /// <summary>
    /// Builds the key of a source.
    /// </summary>
    /// <param name="email">The typed address.</param>
    /// <param name="source">The client's address.</param>
    /// <returns>The key.</returns>
    private static string SourceKey(string email, string? source) => Normalize(email) + "|" + ClientAddress.Key(source);

    /// <summary>
    /// Removes the counters that match a condition.
    /// </summary>
    /// <param name="counters">The counters.</param>
    /// <param name="match">The condition.</param>
    private static void Remove(Dictionary<string, Counter> counters, Func<KeyValuePair<string, Counter>, bool> match)
    {
        foreach (var key in counters.Where(match).Select(static p => p.Key).ToList())
        {
            counters.Remove(key);
        }
    }

    /// <summary>
    /// Normalizes a typed address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The normalized address.</returns>
    private static string Normalize(string email) => email.Trim().ToUpperInvariant();

    /// <summary>
    /// Drops expired counters once there are many (at most once a minute: a look goes through all of them), and when
    /// there are still too many, the sources that no longer wait (their failures would only lengthen a later wait).
    /// </summary>
    /// <param name="now">The current moment.</param>
    private void Prune(DateTimeOffset now)
    {
        var count = _sources.Count + _accounts.Count;
        if (count < PruneFrom || (count < MaxCounters && now - _prunedAt < PrunePeriod))
        {
            return;
        }

        _prunedAt = now;
        Remove(_sources, p => p.Value.Expires <= now);
        Remove(_accounts, p => p.Value.Expires <= now);
        if (_sources.Count + _accounts.Count >= MaxCounters)
        {
            Remove(_sources, p => p.Value.Until <= now);
        }
    }

    /// <summary>
    /// The failures of one source or account.
    /// </summary>
    /// <param name="Failures">The failures.</param>
    /// <param name="Until">The end of the wait.</param>
    /// <param name="Expires">When the counter is forgotten.</param>
    private readonly record struct Counter(int Failures, DateTimeOffset Until, DateTimeOffset Expires);
}
