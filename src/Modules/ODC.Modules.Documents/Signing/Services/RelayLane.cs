using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which the signing library's relay (<c>EuSignProxyEndpoint</c>) holds a request with its body
/// and the provider's answer in memory: at most <see cref="SigningOptions.ProxyConcurrentRequests"/> exchanges at once,
/// whatever the number of people signing (review R3-X03: each may hold up to some 30 MB — a Base64 body of 10 MB decoded,
/// an answer of 20 MB read whole before it is sent (review R6-Q04) —, and the rate limit per person did not bound the
/// sum). An exchange that does not get its turn within <see cref="Wait"/> is refused for now (503
/// <c>relay_busy</c>). One person holds at most <see cref="SigningOptions.ProxyConcurrentRequestsPerPerson"/> places of it
/// (review R4-Y02 = R3-Y01): anyone within the rate limit could send slow exchanges — a host that does not answer, a
/// large answer read slowly — and hold every turn, so nobody else could sign; a request beyond the person's share is
/// refused at once, never queued, so it takes no place in the lane's line either. A request joins the lane before its
/// body is read (<see cref="Join"/>: the person's share counts from there) and takes a turn only with the whole body
/// (<see cref="Place.EnterAsync"/>, review R4-Z01: a body sent slowly held a turn for as long as it was trickled, so a
/// few accounts could hold them all); the bodies of all requests are bounded together by <see cref="MaxBodyMemory"/>
/// (<see cref="Place.TryHold"/>).
/// </summary>
internal sealed class RelayLane : IDisposable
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
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _lane;

    /// <summary>
    /// The places each person holds (by the person's key): reading a body, waiting for a turn or holding one.
    /// </summary>
    private readonly Dictionary<string, int> _held = new(StringComparer.Ordinal);

    /// <summary>
    /// The refusals of each kind since the last one logged, and when that was.
    /// </summary>
    private readonly Dictionary<RelayRefusal, (int Unlogged, DateTimeOffset LoggedAt)> _refusals = [];

    /// <summary>
    /// Guards <see cref="_held"/>, <see cref="_refusals"/> and <see cref="_bodyMemory"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// How many places one person may hold at once.
    /// </summary>
    private readonly int _share;

    /// <summary>
    /// How long a request waits for its turn.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// The clock of the log's aggregation.
    /// </summary>
    private readonly TimeProvider _time;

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
            time)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class with its own size, share and wait (tests).
    /// </summary>
    /// <param name="turns">How many exchanges may be under way at once.</param>
    /// <param name="share">How many places one person may hold.</param>
    /// <param name="wait">How long a request waits for its turn.</param>
    /// <param name="time">The clock (the system's by default).</param>
    internal RelayLane(int turns, int share, TimeSpan wait, TimeProvider? time = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(turns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(share, 1);
        _lane = new SemaphoreSlim(turns, turns);
        _share = share;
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
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free => _lane.CurrentCount;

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
            if (held >= _share)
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
            return (busiest.Key, busiest.Value);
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

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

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
            _entered = await lane._lane.WaitAsync(lane._wait, cancellationToken);
            return _entered;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                if (_entered)
                {
                    lane._lane.Release();
                }

                lane.Leave(person, _memory);
            }
        }
    }
}
