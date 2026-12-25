using ODC.Platform.Infrastructure.Broker;

namespace ODC.Modules.Documents.Documents.Search.Services;

/// <summary>
/// The organizations with files to index soon (singleton, in the memory of this server): it only makes the work prompt, since
/// every round finds what is not indexed by itself. With a broker the other processes are asked too: the work runs in a worker.
/// </summary>
internal sealed class DocumentIndexQueue : IDisposable
{
    /// <summary>
    /// The most organizations another process may ask for before the work takes them (far above any cabinet).
    /// </summary>
    private const int MaxAsked = 10_000;

    /// <summary>
    /// Tells the other processes of the cabinet, or none.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The signals of the other processes, or none.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// The organizations.
    /// </summary>
    private readonly HashSet<Guid> _organizations = [];

    /// <summary>
    /// Guards <see cref="_organizations"/>.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// Wakes the service: at most one sign waits.
    /// </summary>
    private readonly SemaphoreSlim _sign = new(0, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentIndexQueue"/> class.
    /// </summary>
    /// <param name="signals">The signals between the processes (none in a process alone).</param>
    public DocumentIndexQueue(ISignals? signals = null)
    {
        _signals = signals;
        _subscription = signals?.Subscribe(SignalNames.IndexDue, RequestHere);
    }

    /// <summary>
    /// Asks to index the files of an organization soon.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    public void Request(Guid organizationId)
    {
        RequestHere([organizationId]);
        _signals?.Publish(SignalNames.IndexDue, organizationId);
    }

    /// <summary>
    /// Waits until an organization is asked for.
    /// </summary>
    /// <param name="longest">The longest wait.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations asked for, or none after the whole wait.</returns>
    public async Task<IReadOnlySet<Guid>> WaitAsync(TimeSpan longest, CancellationToken cancellationToken)
    {
        _ = await _sign.WaitAsync(longest, cancellationToken);
        lock (_gate)
        {
            var asked = _organizations.ToHashSet();
            _organizations.Clear();
            return asked;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _subscription?.Dispose();
        _sign.Dispose();
    }

    /// <summary>
    /// Asks this process alone (another one asked it, or its own work goes on).
    /// </summary>
    /// <param name="organizationIds">The organizations.</param>
    internal void RequestHere(IReadOnlyList<Guid> organizationIds)
    {
        lock (_gate)
        {
            foreach (var id in organizationIds.TakeWhile(_ => _organizations.Count < MaxAsked))
            {
                _ = _organizations.Add(id);
            }

            if (_organizations.Count > 0 && _sign.CurrentCount == 0)
            {
                _ = _sign.Release();
            }
        }
    }
}
