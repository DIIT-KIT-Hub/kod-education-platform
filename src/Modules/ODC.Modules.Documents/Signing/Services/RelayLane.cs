using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The lane of the server in which the signing library's relay (<c>EuSignProxyEndpoint</c>) holds a request with its body
/// and the provider's answer in memory: at most <see cref="SigningOptions.ProxyConcurrentRequests"/> exchanges at once,
/// whatever the number of people signing (review R3-X03: each may hold up to some 30 MB — a Base64 body of 10 MB decoded,
/// an answer of 20 MB read whole before it is sent (review R6-Q04) —, and the rate limit per person did not bound the
/// sum). An exchange that does not get its turn within <see cref="Wait"/> is refused for now (503
/// <c>relay_busy</c>).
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
    /// How long a request waits for its turn.
    /// </summary>
    private readonly TimeSpan _wait;

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class.
    /// </summary>
    /// <param name="options">The signing settings.</param>
    public RelayLane(IOptions<SigningOptions> options)
        : this(options?.Value.ProxyConcurrentRequests ?? throw new ArgumentNullException(nameof(options)), Wait)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RelayLane"/> class with its own size and wait (tests).
    /// </summary>
    /// <param name="turns">How many exchanges may be under way at once.</param>
    /// <param name="wait">How long a request waits for its turn.</param>
    internal RelayLane(int turns, TimeSpan wait)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(turns, 1);
        _lane = new SemaphoreSlim(turns, turns);
        _wait = wait;
    }

    /// <summary>
    /// Gets how many turns are free now (for the tests).
    /// </summary>
    internal int Free => _lane.CurrentCount;

    /// <summary>
    /// Waits for a turn.
    /// </summary>
    /// <param name="cancellationToken">The browser's request.</param>
    /// <returns>The turn (dispose it to give it back), or <see langword="null"/> when none came in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken)
        => await _lane.WaitAsync(_wait, cancellationToken) ? new Turn(_lane) : null;

    /// <inheritdoc />
    public void Dispose() => _lane.Dispose();

    /// <summary>
    /// A turn of the lane, given back once.
    /// </summary>
    /// <param name="lane">The lane.</param>
    private sealed class Turn(SemaphoreSlim lane) : IDisposable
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
                lane.Release();
            }
        }
    }
}
