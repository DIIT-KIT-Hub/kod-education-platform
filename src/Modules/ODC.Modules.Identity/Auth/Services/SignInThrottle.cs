using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Services;

/// <summary>
/// Slows down password guessing without letting anyone lock an account out from afar. Wrong passwords are counted per
/// typed address and client (an IPv6 client by its /64): after <see cref="FreeFailures"/> that source waits, twice as long
/// after every further failure, up to <see cref="MaxDelay"/> — the owner signing in from elsewhere is not affected. Only a
/// guess from everywhere (<see cref="AccountLockThreshold"/> failures of one account within an hour, whatever the source)
/// locks the account for <see cref="AccountLockout"/>.
/// </summary>
/// <remarks>The counters live in the memory of this server (one instance; several need a shared store).</remarks>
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
    /// How long a guess from everywhere locks the account.
    /// </summary>
    public static readonly TimeSpan AccountLockout = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The longest wait of one source.
    /// </summary>
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(15);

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
    /// <returns><see langword="true"/> when the account's failures from everywhere reached the lock threshold.</returns>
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
            _accounts[account] = new Counter(total, now, counting ? counted.Expires : now + AccountWindow);
            return total == AccountLockThreshold;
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
    /// Normalizes a typed address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The normalized address.</returns>
    private static string Normalize(string email) => email.Trim().ToUpperInvariant();

    /// <summary>
    /// Drops expired counters once there are many.
    /// </summary>
    /// <param name="now">The current moment.</param>
    private void Prune(DateTimeOffset now)
    {
        if (_sources.Count + _accounts.Count < 10_000)
        {
            return;
        }

        foreach (var key in _sources.Where(p => p.Value.Expires <= now).Select(static p => p.Key).ToList())
        {
            _sources.Remove(key);
        }

        foreach (var key in _accounts.Where(p => p.Value.Expires <= now).Select(static p => p.Key).ToList())
        {
            _accounts.Remove(key);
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
