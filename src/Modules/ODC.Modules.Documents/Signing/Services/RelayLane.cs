using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which the signing library's relay (<c>EuSignProxyEndpoint</c>) holds a request with its body
/// and the provider's answer in memory: at most <see cref="SigningOptions.ProxyConcurrentRequests"/> exchanges at once,
/// whatever the number of people signing (review R3-X03: each may hold up to some 30 MB — a Base64 body of 10 MB decoded,
/// an answer of 20 MB read whole before it is sent (review R6-Q04) —, and the rate limit per person did not bound the
/// sum). An exchange that does not get its turn within <see cref="Wait"/> is refused for now (503
/// <c>relay_busy</c>). One person holds at most <see cref="SigningOptions.ProxyConcurrentRequestsPerPerson"/> turns of it
/// (review R4-Y02 = R3-Y01): anyone within the rate limit could send slow exchanges — a host that does not answer, a
/// large answer read slowly — and hold every turn, so nobody else could sign; a request beyond the person's share is
/// refused at once, never queued, so it takes no place in the lane's line either.
/// </summary>
internal sealed class RelayLane : IDisposable
{
    /// <summary>
    /// How long a request waits for its turn: short, since the signing library waits for the relay's answer.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The turns.
    /// </summary>
    private readonly SemaphoreSlim _lane;

    /// <summary>
    /// The turns each person holds or waits for (by the person's key).
    /// </summary>
    private readonly Dictionary<string, int> _held = new(StringComparer.Ordinal);

    /// <summary>
    /// Guards <see cref="_held"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// How many turns one person may hold or wait for at once.
    /// </summary>
    private readonly int _share;

    /// <summary>
    /// How long a request waits for its turn.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class.
    /// </summary>
    /// <param name="options">The signing settings.</param>
    public RelayLane(IOptions<SigningOptions> options)
        : this(
            options?.Value.ProxyConcurrentRequests ?? throw new ArgumentNullException(nameof(options)),
            options.Value.ProxyConcurrentRequestsPerPerson,
            Wait)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class with its own size, share and wait (tests).
    /// </summary>
    /// <param name="turns">How many exchanges may be under way at once.</param>
    /// <param name="share">How many of them one person may hold or wait for.</param>
    /// <param name="wait">How long a request waits for its turn.</param>
    internal RelayLane(int turns, int share, TimeSpan wait)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(turns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(share, 1);
        _lane = new SemaphoreSlim(turns, turns);
        _share = share;
        _wait = wait;
    }

    /// <summary>
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free => _lane.CurrentCount;

    /// <summary>
    /// Waits for a turn of a person: refused at once when the person already holds or waits for their share, else after
    /// <see cref="Wait"/> without one.
    /// </summary>
    /// <param name="person">The person's key (the account's identifier).</param>
    /// <param name="cancellationToken">The browser's request.</param>
    /// <returns>The turn (dispose it to give it back), or why there is none.</returns>
    public async Task<Entry> EnterAsync(string person, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(person);
        lock (_gate)
        {
            var held = _held.GetValueOrDefault(person);
            if (held >= _share)
            {
                return new Entry(null, OverShare: true);
            }

            _held[person] = held + 1;
        }

        var entered = false;
        try
        {
            entered = await _lane.WaitAsync(_wait, cancellationToken);
        }
        finally
        {
            if (!entered)
            {
                Leave(person);
            }
        }

        return entered ? new Entry(new Turn(this, person), OverShare: false) : new Entry(null, OverShare: false);
    }

    /// <summary>
    /// Tells who holds or waits for the most turns now (the log of a busy lane names the person, never an address).
    /// </summary>
    /// <returns>The person's key and their turns, or <see langword="null"/> when nobody holds one.</returns>
    public (string Person, int Turns)? Busiest()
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

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// Tells how many turns a person holds or waits for (for the tests).
    /// </summary>
    /// <param name="person">The person's key.</param>
    /// <returns>The turns.</returns>
    internal int HeldBy(string person)
    {
        lock (_gate)
        {
            return _held.GetValueOrDefault(person);
        }
    }

    /// <summary>
    /// Gives a person's place back.
    /// </summary>
    /// <param name="person">The person's key.</param>
    private void Leave(string person)
    {
        lock (_gate)
        {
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
    /// What a request got from the lane.
    /// </summary>
    /// <param name="Turn">The turn (dispose it to give it back), or <see langword="null"/> when refused.</param>
    /// <param name="OverShare">Whether it was refused at once because the person already holds their share.</param>
    public readonly record struct Entry(IDisposable? Turn, bool OverShare);

    /// <summary>
    /// A turn of the lane, given back once.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <param name="person">The person holding it.</param>
    private sealed class Turn(RelayLane lane, string person) : IDisposable
    {
        /// <summary>
        /// Whether it was given back.
        /// </summary>
        private int _released;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                lane._lane.Release();
                lane.Leave(person);
            }
        }
    }
}
