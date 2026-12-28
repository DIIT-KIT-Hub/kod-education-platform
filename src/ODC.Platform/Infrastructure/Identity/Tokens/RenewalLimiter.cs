using ODC.Platform.Security;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Bounds how often one sign-in renews its tokens (review PIPE-03): every renewal reads the account and its
/// permissions in each organization of the person, and a browser needs one in five minutes. A refusal rotates nothing and
/// ends nothing. Only authentic refresh tokens of standing sign-ins are counted: whoever merely knows the identifier of a
/// sign-in cannot use up its share.
/// </summary>
/// <remarks>
/// The constants are the limits of the cabinet. The counts live in the memory of one server, so each enforces its share
/// (<see cref="RateLimitShare"/>: divided by the servers, rounded up, never below 1); a browser the balancer keeps on one
/// server has that share. Even one rotation a minute is enough for it: a token is renewed once in some five minutes.
/// </remarks>
/// <param name="timeProvider">The clock.</param>
/// <param name="servers">The servers of the cabinet (<c>Organizations:Servers</c>).</param>
internal sealed class RenewalLimiter(TimeProvider timeProvider, int servers)
{
    /// <summary>
    /// The rotations of one sign-in within <see cref="Period"/>, on every server together.
    /// </summary>
    public const int MaxRotations = 30;

    /// <summary>
    /// The answers to the previous token of one sign-in within <see cref="Period"/>: the requests a page sent at once while
    /// one of them rotated the token (a page full of photos sends many).
    /// </summary>
    public const int MaxRepeats = 300;

    /// <summary>
    /// The most refused proofs of the device's key of one sign-in that are audited and told what was wrong in a
    /// <see cref="Period"/>: a browser with the key sends none that is wrong, and whoever only holds the cookie fills no
    /// audit trail. Every proof is still read and checked: a right one renews whatever was refused before it (review
    /// R1-D03: wrong proofs sent with a cookie replaced long ago kept the genuine device from renewing).
    /// </summary>
    public const int MaxRefusedProofs = 5;

    /// <summary>
    /// The time a count lasts, from the first renewal in it.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The sign-ins counted at once. Each must have renewed its tokens within a minute, so a server never gets near it;
    /// beyond it a further sign-in is served uncounted rather than refused.
    /// </summary>
    private const int MaxSignIns = 100_000;

    /// <summary>
    /// The rotations this server allows.
    /// </summary>
    private readonly int _rotations = RateLimitShare.Of(MaxRotations, servers);

    /// <summary>
    /// The answers to the previous token this server allows.
    /// </summary>
    private readonly int _repeats = RateLimitShare.Of(MaxRepeats, servers);

    /// <summary>
    /// The refused proofs this server allows.
    /// </summary>
    private readonly int _refusedProofs = RateLimitShare.Of(MaxRefusedProofs, servers);

    /// <summary>
    /// Guards the counts.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// The counts by sign-in.
    /// </summary>
    private readonly Dictionary<Guid, Renewals> _signIns = [];

    /// <summary>
    /// When the counts that are over are removed next.
    /// </summary>
    private DateTimeOffset _sweepAt;

    /// <summary>
    /// Tells whether a sign-in used up its share.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="rotates">Whether the token would be rotated, or the current one given to a parallel request.</param>
    /// <returns>When to try again, or <see langword="null"/> while there is room.</returns>
    public TimeSpan? FindPause(Guid signInId, bool rotates)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (!_signIns.TryGetValue(signInId, out var renewals) || renewals.EndsAt <= now)
            {
                return null;
            }

            var isFull = rotates ? renewals.Rotations >= _rotations : renewals.Repeats >= _repeats;
            return isFull ? renewals.EndsAt - now : null;
        }
    }

    /// <summary>
    /// Tells how long a sign-in whose proofs were refused too often waits before another wrong one is audited and answered
    /// in full. It is asked only once a proof proved wrong: a right one never waits for it.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <returns>The pause, or <see langword="null"/> when a wrong proof is still counted and audited.</returns>
    public TimeSpan? FindProofPause(Guid signInId)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            return _signIns.TryGetValue(signInId, out var renewals) && renewals.EndsAt > now && renewals.RefusedProofs >= _refusedProofs
                ? renewals.EndsAt - now
                : null;
        }
    }

    /// <summary>
    /// Counts a refused proof of a sign-in.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    public void CountRefusedProof(Guid signInId) => Add(signInId, static renewals => renewals with { RefusedProofs = renewals.RefusedProofs + 1 });

    /// <summary>
    /// Counts a renewal that happened. Rotations are counted once saved: of parallel requests with one token a single one
    /// rotates, and the others must not use up the share.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="rotated">Whether the token was rotated, or the current one given to a parallel request.</param>
    public void Count(Guid signInId, bool rotated)
        => Add(signInId, renewals => rotated ? renewals with { Rotations = renewals.Rotations + 1 } : renewals with { Repeats = renewals.Repeats + 1 });

    /// <summary>
    /// Adds to what is counted of a sign-in in the current period.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="add">Gives the new counts.</param>
    private void Add(Guid signInId, Func<Renewals, Renewals> add)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_sweepAt <= now)
            {
                Sweep(now);
            }

            var known = _signIns.TryGetValue(signInId, out var renewals);
            if (!known && _signIns.Count >= MaxSignIns)
            {
                return;
            }

            if (!known || renewals.EndsAt <= now)
            {
                renewals = new Renewals(now + Period, 0, 0, 0);
            }

            _signIns[signInId] = add(renewals);
        }
    }

    /// <summary>
    /// Removes the counts that are over.
    /// </summary>
    /// <param name="now">The current moment.</param>
    private void Sweep(DateTimeOffset now)
    {
        _sweepAt = now + Period;
        foreach (var (id, renewals) in _signIns)
        {
            if (renewals.EndsAt <= now)
            {
                _signIns.Remove(id);
            }
        }
    }

    /// <summary>
    /// The renewals of one sign-in.
    /// </summary>
    /// <param name="EndsAt">When the count is over.</param>
    /// <param name="Rotations">The rotations.</param>
    /// <param name="Repeats">The answers to the previous token.</param>
    /// <param name="RefusedProofs">The refused proofs of the device's key.</param>
    private readonly record struct Renewals(DateTimeOffset EndsAt, int Rotations, int Repeats, int RefusedProofs);
}
