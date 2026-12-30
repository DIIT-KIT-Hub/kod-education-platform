using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which the signing library's relay (<c>EuSignRelay</c>) holds a request with its body
/// and the provider's answer in memory: at most <see cref="SigningOptions.ProxyConcurrentRequests"/> exchanges at once,
/// whatever the number of people signing (review R3-X03: each may hold up to some 30 MB — a Base64 body of 10 MB decoded,
/// an answer of 20 MB read whole before it is sent (review R6-Q04) —, and the rate limit per person did not bound the
/// sum). An exchange that does not get its turn within <see cref="Wait"/> is refused for now (503
/// <c>relay_busy</c>). One person holds at most <see cref="SigningOptions.ProxyConcurrentRequestsPerPerson"/> places of it
/// (review R4-Y02 = R3-Y01): anyone within the rate limit could send slow exchanges — a host that does not answer, a
/// large answer read slowly — and hold every turn, so nobody else could sign; a request beyond the person's share is
/// refused at once, never queued, so it takes no place in the lane's line either. The share alone left the whole lane to
/// a few accounts with a slow provider (review R4-Y02 of round 10: four shares of four are its sixteen turns), so
/// everybody's first turn comes before anybody's second: the turns people hold beyond their first one are together at most
/// <see cref="SigningOptions.ProxyExtraRequests"/> (a quarter of the lane by default), and a turn given back goes to the
/// earliest request of a person who holds none. <c>n</c> people therefore never hold more than <c>n</c> turns and the extra
/// ones: with the default settings twelve accounts, not four, are needed to keep a thirteenth waiting. A request joins the lane before its
/// body is read (<see cref="Join"/>: the person's share counts from there) and takes a turn only with the whole body
/// (<see cref="Place.EnterAsync"/>, review R4-Z01: a body sent slowly held a turn for as long as it was trickled, so a
/// few accounts could hold them all); the bodies of all requests are bounded together by <see cref="MaxBodyMemory"/>
/// (<see cref="Place.TryHold"/>).
/// </summary>
internal sealed class RelayLane
{
    /// <summary>
    /// How long a request waits for its turn: short, since the signing library waits for the relay's answer.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The most one body holds decoded: 10 MB of Base64 text.
    /// </summary>
    internal const int BodyMemoryPerTurn = 7_500_000;

    /// <summary>
    /// How often a refusal of one kind is logged at most (review R4-Z04: a busy lane wrote a warning per request).
    /// </summary>
    internal static readonly TimeSpan RefusalLogInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The turns each person holds (by the person's key; nobody with none).
    /// </summary>
    private readonly Dictionary<string, int> _turns = new(StringComparer.Ordinal);

    /// <summary>
    /// The requests waiting for a turn, the earliest first.
    /// </summary>
    private readonly LinkedList<Waiter> _line = new();

    /// <summary>
    /// The places each person holds (by the person's key): reading a body, waiting for a turn or holding one.
    /// </summary>
    private readonly Dictionary<string, int> _held = new(StringComparer.Ordinal);

    /// <summary>
    /// The refusals of each kind since the last one logged, and when that was.
    /// </summary>
    private readonly Dictionary<RelayRefusal, (int Unlogged, DateTimeOffset LoggedAt)> _refusals = [];

    /// <summary>
    /// Guards the state of the lane: the turns, the line, the places, the refusals and the memory.
    /// </summary>
    private readonly Lock _gate = new();


    /// <summary>
    /// How many turns all people together may hold beyond their first ones.
    /// </summary>
    private readonly int _extra;

    /// <summary>
    /// How long a request waits for its turn.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// The clock of the log's aggregation.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// The turns nobody holds.
    /// </summary>
    private int _free;

    /// <summary>
    /// The memory the bodies hold now, beyond the first block of each.
    /// </summary>
    private long _bodyMemory;

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class.
    /// </summary>
    /// <param name="options">The signing settings.</param>
    /// <param name="time">The clock.</param>
    public RelayLane(IOptions<SigningOptions> options, TimeProvider time)
        : this(
            options?.Value.ProxyConcurrentRequests ?? throw new ArgumentNullException(nameof(options)),
            options.Value.ProxyConcurrentRequestsPerPerson,
            Wait,
            time,
            options.Value.ProxyExtraRequests)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class with its own size, share and wait (tests).
    /// </summary>
    /// <param name="turns">How many exchanges may be under way at once.</param>
    /// <param name="share">How many places one person may hold.</param>
    /// <param name="wait">How long a request waits for its turn.</param>
    /// <param name="time">The clock (the system's by default).</param>
    /// <param name="extra">How many turns all people together may hold beyond their first ones (a quarter of the turns by
    /// default).</param>
    internal RelayLane(int turns, int share, TimeSpan wait, TimeProvider? time = null, int? extra = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(turns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(share, 1);
        _free = turns;
        Share = share;
        _extra = extra ?? turns / 4;
        ArgumentOutOfRangeException.ThrowIfNegative(_extra, nameof(extra));
        Size = turns;
        _wait = wait;
        _time = time ?? TimeProvider.System;
        MaxBodyMemory = (long)turns * BodyMemoryPerTurn;
    }

    /// <summary>
    /// Gets the most memory the bodies of the whole server hold at once (review R4-Z01), beyond the first block of each:
    /// what the turns' largest bodies need, so the bodies read before a turn add nothing to the lane's bound.
    /// </summary>
    internal long MaxBodyMemory { get; }

    /// <summary>
    /// Gets the longest body, Base64 text, the exchanges of this lane send on; the relay's own limit holds beside it.
    /// </summary>
    internal int MaxRequest { get; init; } = int.MaxValue;

    /// <summary>
    /// Gets the largest answer of a provider the exchanges of this lane pass on, in bytes; the relay's own limits hold beside it.
    /// </summary>
    internal int MaxAnswer { get; init; } = int.MaxValue;

    /// <summary>
    /// Gets what the log says instead of the person who holds the most places, or <see langword="null"/> to name them: people
    /// without an account are known by their address, which no log holds.
    /// </summary>
    internal string? HolderInLog { get; init; }

    /// <summary>
    /// Gets what sets the turns and the memory of this lane, for the log.
    /// </summary>
    internal string SizeSetting { get; init; } = "Signing:ProxyConcurrentRequests, Signing:ProxyExtraRequests";

    /// <summary>
    /// Gets what sets the share of a person in this lane, for the log.
    /// </summary>
    internal string ShareSetting { get; init; } = "Signing:ProxyConcurrentRequestsPerPerson";

    /// <summary>
    /// Gets how many places one person may hold at once.
    /// </summary>
    internal int Share { get; }

    /// <summary>
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free
    {
        get
        {
            lock (_gate)
            {
                return _free;
            }
        }
    }

    /// <summary>
    /// Gets the number of turns.
    /// </summary>
    private int Size { get; }

    /// <summary>
    /// Takes a place for a person's request, before its body is read: refused at once when the person already holds their
    /// share.
    /// </summary>
    /// <param name="person">The person's key (the account's identifier).</param>
    /// <returns>The place (dispose it to give it, its turn and its memory back), or <see langword="null"/> beyond the
    /// share.</returns>
    public Place? Join(string person)
    {
        ArgumentNullException.ThrowIfNull(person);
        lock (_gate)
        {
            var held = _held.GetValueOrDefault(person);
            if (held >= Share)
            {
                return null;
            }

            _held[person] = held + 1;
        }

        return new Place(this, person);
    }

    /// <summary>
    /// Tells who holds the most places now (the log of a busy lane names the person, never an address).
    /// </summary>
    /// <returns>The person's key and their places, or <see langword="null"/> when nobody holds one.</returns>
    public (string Person, int Places)? Busiest()
    {
        lock (_gate)
        {
            if (_held.Count == 0)
            {
                return null;
            }

            var busiest = _held.MaxBy(static pair => pair.Value);
            return (HolderInLog ?? busiest.Key, busiest.Value);
        }
    }

    /// <summary>
    /// Counts a refused request and tells whether to log it now: the first of its kind at once, then at most one line per
    /// <see cref="RefusalLogInterval"/> with the number since the line before (review R4-Z04).
    /// </summary>
    /// <param name="refusal">Why it was refused.</param>
    /// <returns>The refusals to report, or <see langword="null"/> when this one waits for the next line.</returns>
    public int? CountRefusal(RelayRefusal refusal)
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            var known = _refusals.TryGetValue(refusal, out var last);
            if (known && now - last.LoggedAt < RefusalLogInterval)
            {
                _refusals[refusal] = (last.Unlogged + 1, last.LoggedAt);
                return null;
            }

            _refusals[refusal] = (0, now);
            return last.Unlogged + 1;
        }
    }

    /// <summary>
    /// Tells how many places a person holds (for the tests).
    /// </summary>
    /// <param name="person">The person's key.</param>
    /// <returns>The places.</returns>
    internal int HeldBy(string person)
    {
        lock (_gate)
        {
            return _held.GetValueOrDefault(person);
        }
    }

    /// <summary>
    /// Puts a person's request in the line for a turn; it gets one at once when there is one for it.
    /// </summary>
    /// <param name="person">The person's key.</param>
    /// <returns>The request in the line, its turn already granted or not.</returns>
    private Waiter Line(string person)
    {
        var waiter = new Waiter(person);
        lock (_gate)
        {
            _line.AddLast(waiter);
            GrantTurns();
        }

        return waiter;
    }

    /// <summary>
    /// Takes a request that no longer waits out of the line.
    /// </summary>
    /// <param name="waiter">The request.</param>
    /// <returns>Whether it held no turn; <see langword="false"/>: one was granted before, and the request has to give it
    /// back.</returns>
    private bool Withdraw(Waiter waiter)
    {
        lock (_gate)
        {
            return _line.Remove(waiter);
        }
    }

    /// <summary>
    /// Gives a person's turn back; the next request of the line gets it.
    /// </summary>
    /// <param name="person">The person's key.</param>
    private void GiveTurnBack(string person)
    {
        lock (_gate)
        {
            _free++;
            if (--_turns[person] == 0)
            {
                _turns.Remove(person);
            }

            GrantTurns();
        }
    }

    /// <summary>
    /// Grants the free turns (inside the lock): first to the earliest request of a person who holds none, else to the
    /// earliest one while the turns beyond people's first ones stay within their bound. A turn may stay free while only
    /// further requests of people who hold one wait: it is kept for the next person.
    /// </summary>
    private void GrantTurns()
    {
        while (_free > 0 && _line.First is { } earliest)
        {
            var next = earliest;
            while (next is not null && _turns.ContainsKey(next.Value.Person))
            {
                next = next.Next;
            }

            if (next is null)
            {
                // The turns held beyond one each.
                if (Size - _free - _turns.Count >= _extra)
                {
                    return;
                }

                next = earliest;
            }

            _line.Remove(next);
            _free--;
            _turns[next.Value.Person] = _turns.GetValueOrDefault(next.Value.Person) + 1;
            next.Value.Granted.SetResult();
        }
    }

    /// <summary>
    /// Takes memory for a body, if the server's bound allows it.
    /// </summary>
    /// <param name="bytes">How much.</param>
    /// <returns>Whether it was taken.</returns>
    private bool TryTake(int bytes)
    {
        lock (_gate)
        {
            if (_bodyMemory + bytes > MaxBodyMemory)
            {
                return false;
            }

            _bodyMemory += bytes;
            return true;
        }
    }

    /// <summary>
    /// Gives a person's place back, with the memory of its body.
    /// </summary>
    /// <param name="person">The person's key.</param>
    /// <param name="memory">The memory.</param>
    private void Leave(string person, long memory)
    {
        lock (_gate)
        {
            _bodyMemory -= memory;
            var held = _held.GetValueOrDefault(person) - 1;
            if (held <= 0)
            {
                _held.Remove(person);
            }
            else
            {
                _held[person] = held;
            }
        }
    }

    /// <summary>
    /// A request's place in the lane, given back once with everything it holds. One request uses it, one step after
    /// another.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <param name="person">The person holding it.</param>
    internal sealed class Place(RelayLane lane, string person) : IDisposable
    {
        /// <summary>
        /// The memory of the body, beyond its first block.
        /// </summary>
        private long _memory;

        /// <summary>
        /// Whether it holds a turn.
        /// </summary>
        private bool _entered;

        /// <summary>
        /// Whether it was given back.
        /// </summary>
        private int _released;

        /// <summary>
        /// Takes memory for the next block of the body.
        /// </summary>
        /// <param name="bytes">How much.</param>
        /// <returns>Whether the server's bound (<see cref="MaxBodyMemory"/>) allows it now.</returns>
        public bool TryHold(int bytes)
        {
            if (!lane.TryTake(bytes))
            {
                return false;
            }

            _memory += bytes;
            return true;
        }

        /// <summary>
        /// Waits for a turn of the exchange with the provider, at most <see cref="Wait"/>.
        /// </summary>
        /// <param name="cancellationToken">The browser's request.</param>
        /// <returns>Whether the place got one.</returns>
        public async Task<bool> EnterAsync(CancellationToken cancellationToken)
        {
            var waiter = lane.Line(person);
            try
            {
                await waiter.Granted.Task.WaitAsync(lane._wait, cancellationToken);
            }
            catch (TimeoutException)
            {
                // Refused below, unless the turn came at the last moment.
            }
            finally
            {
                // A turn granted while the wait ended is this place's, whatever ended it: Dispose gives it back.
                _entered = !lane.Withdraw(waiter);
            }

            return _entered;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                if (_entered)
                {
                    lane.GiveTurnBack(person);
                }

                lane.Leave(person, _memory);
            }
        }
    }

    /// <summary>
    /// A request in the line for a turn.
    /// </summary>
    /// <param name="person">The person's key.</param>
    private sealed class Waiter(string person)
    {
        /// <summary>
        /// Gets the person's key.
        /// </summary>
        public string Person { get; } = person;

        /// <summary>
        /// Gets what completes when the request gets its turn (its continuation never runs inside the lock).
        /// </summary>
        public TaskCompletionSource Granted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
