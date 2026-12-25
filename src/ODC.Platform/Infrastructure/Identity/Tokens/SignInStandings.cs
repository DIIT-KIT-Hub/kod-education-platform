using System.Collections.Concurrent;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Shared.Realtime;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// What this server knows about the sign-ins that stood a moment ago, for <see cref="Lifetime"/>: a read asks whether its
/// sign-in still stands like a change does, but the requests of one page share one query. A sign-in ended on this server
/// stops reading at once (<see cref="Changed"/>), one ended on another server within the lifetime, with a broker as soon
/// as its signal comes: the answers are then forgotten and the database is asked again, the signal itself ends nothing.
/// Only standing sign-ins are kept: one that ended is asked about again. Told of an end, it also closes the live
/// connections of the sign-in (review PIPE-04).
/// </summary>
public sealed class SignInStandings
{
    /// <summary>
    /// How long an answer of the database is used: the longest a sign-in ended on another server still reads.
    /// </summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often the answers nobody asked about again are removed.
    /// </summary>
    private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// Closes the live connections, or none where nothing serves them.
    /// </summary>
    private readonly ILiveSignIns? _live;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The answers by sign-in.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, Answer> _answers = new();

    /// <summary>
    /// The current generation: an answer of an earlier one is not used.
    /// </summary>
    private long _generation;

    /// <summary>
    /// When the unused answers were removed last (UTC ticks).
    /// </summary>
    private long _sweptAt;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInStandings"/> class.
    /// </summary>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="live">Closes the live connections; none where nothing serves them (the tests of the platform).</param>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public SignInStandings(TimeProvider timeProvider, ILiveSignIns? live = null, ISignals? signals = null)
    {
        _time = timeProvider;
        _live = live;
        _signals = signals;
        _ = signals?.Subscribe(SignalNames.SignInEnded, _ => Changed());
    }

    /// <summary>
    /// Gets the current generation: read it before asking the database and give it to <see cref="Keep"/>, so an answer that
    /// was under way while a sign-in ended is not used afterwards.
    /// </summary>
    public long Generation => Interlocked.Read(ref _generation);

    /// <summary>
    /// Finds a sign-in that stood within the last <see cref="Lifetime"/>.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="userId">The account.</param>
    /// <returns>The sign-in, or <see langword="null"/> when the database must be asked.</returns>
    public SignInStanding? Find(Guid signInId, Guid userId)
    {
        var now = _time.GetUtcNow();
        return _answers.TryGetValue(signInId, out var answer)
            && answer.Generation == Generation
            && answer.At + Lifetime > now
            && answer.Standing.ExpiresAt > now
            && answer.Standing.UserId == userId
                ? answer.Standing
                : null;
    }

    /// <summary>
    /// Keeps an answer of the database.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    /// <param name="standing">The answer.</param>
    /// <param name="generation">The <see cref="Generation"/> before the database was asked.</param>
    public void Keep(Guid signInId, SignInStanding standing, long generation)
    {
        ArgumentNullException.ThrowIfNull(standing);
        var now = _time.GetUtcNow();
        _answers[signInId] = new Answer(standing, now, generation);

        var swept = Interlocked.Read(ref _sweptAt);
        if (now.UtcTicks - swept >= SweepInterval.Ticks && Interlocked.CompareExchange(ref _sweptAt, now.UtcTicks, swept) == swept)
        {
            foreach (var (id, answer) in _answers)
            {
                if (answer.At + Lifetime <= now)
                {
                    _answers.TryRemove(new KeyValuePair<Guid, Answer>(id, answer));
                }
            }
        }
    }

    /// <summary>
    /// Forgets every answer: a sign-in was ended or an account's security stamp changed on this server.
    /// </summary>
    public void Changed() => Interlocked.Increment(ref _generation);

    /// <summary>
    /// A sign-in was ended on this server: it reads no more and its live connections close.
    /// </summary>
    /// <param name="signInId">The sign-in.</param>
    public void Ended(Guid signInId)
    {
        Changed();
        _live?.Close(signInId);
        _signals?.Publish(SignalNames.SignInEnded);
    }

    /// <summary>
    /// The security stamp of an account changed on this server: every sign-in but the one that goes on reads no more and
    /// loses its live connections.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="continuingSignInId">The sign-in of the person who made the change themselves, or
    /// <see langword="null"/>. Should it not go on after all, the regular check of the connections closes it.</param>
    public void StampChanged(Guid userId, Guid? continuingSignInId)
    {
        Changed();
        _live?.CloseAll(userId, continuingSignInId);
        _signals?.Publish(SignalNames.SignInEnded);
    }

    /// <summary>
    /// An answer of the database.
    /// </summary>
    /// <param name="Standing">The sign-in.</param>
    /// <param name="At">When it was read.</param>
    /// <param name="Generation">The generation it was read in.</param>
    private sealed record Answer(SignInStanding Standing, DateTimeOffset At, long Generation);
}
