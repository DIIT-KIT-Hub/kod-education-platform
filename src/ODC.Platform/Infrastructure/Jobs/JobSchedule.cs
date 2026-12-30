using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Which organizations are expected to have a job to do, and when: kept in the memory of the worker, told by the orders of
/// this process, by the signals of the others and by the sweep of the databases. The organizations are served in turn, one
/// job each, so a long queue of one keeps nobody else waiting.
/// </summary>
internal sealed class JobSchedule : IDisposable
{
    /// <summary>
    /// The longest wait of a worker with nothing to do; whatever is expected meanwhile wakes it.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Sends the signals to the other processes.
    /// </summary>
    private readonly ISignals? _signals;

    /// <summary>
    /// The subscription to the signals.
    /// </summary>
    private readonly IDisposable? _subscription;

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly TimeProvider _time;

    /// <summary>
    /// Whether this process runs jobs: one that does not remembers nothing it would never do.
    /// </summary>
    private readonly bool _runs;

    /// <summary>
    /// Guards the state.
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// When each organization is expected to have a job of each lane.
    /// </summary>
    private readonly Dictionary<(Guid Organization, JobLane Lane), DateTimeOffset> _due = [];

    /// <summary>
    /// The organization served last, by lane.
    /// </summary>
    private readonly Dictionary<JobLane, Guid> _served = [];

    /// <summary>
    /// Completed when something new is expected, and replaced then.
    /// </summary>
    private TaskCompletionSource _pulse = NewPulse();

    /// <summary>
    /// Initializes a new instance of the <see cref="JobSchedule"/> class.
    /// </summary>
    /// <param name="time">The clock.</param>
    /// <param name="signals">The signals between the processes.</param>
    /// <param name="role">What this process does; without it, everything.</param>
    public JobSchedule(TimeProvider time, ISignals? signals = null, IProcessRole? role = null)
    {
        _time = time;
        _signals = signals;
        _runs = role?.RunsBackgroundWork ?? true;
        _subscription = _runs ? signals?.Subscribe(SignalNames.JobDue, ExpectNow) : null;
    }

    /// <summary>
    /// Tells every worker that an organization has a job to do; called after the commit.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    public void Request(Guid organizationId)
    {
        ExpectNow([organizationId]);
        _signals?.Publish(SignalNames.JobDue, organizationId);
    }

    /// <summary>
    /// Expects a job of an organization in a while; an earlier expectation stays.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="lane">The lane.</param>
    /// <param name="wait">In how long.</param>
    public void Expect(Guid organizationId, JobLane lane, TimeSpan wait)
    {
        if (!_runs)
        {
            return;
        }

        var due = _time.GetUtcNow() + wait;
        lock (_gate)
        {
            if (!_due.TryGetValue((organizationId, lane), out var known) || due < known)
            {
                _due[(organizationId, lane)] = due;
                Pulse();
            }
        }
    }

    /// <summary>
    /// Takes the next organization that is due, in turn, and forgets it: whoever takes it tells when it is due again.
    /// </summary>
    /// <param name="lanes">The lanes of the worker, in the order it looks into them, each in all the organizations.</param>
    /// <returns>The organization and the lane, or <see langword="null"/> when none is due.</returns>
    public (Guid Organization, JobLane Lane)? Take(IReadOnlyList<JobLane> lanes)
    {
        ArgumentNullException.ThrowIfNull(lanes);
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (var lane in lanes)
            {
                if (TakeOf(lane, now) is { } next)
                {
                    return next;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Waits until something is due in the lanes of a worker, or newly expected in any.
    /// </summary>
    /// <param name="lanes">The lanes of the worker.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task WaitAsync(IReadOnlyList<JobLane> lanes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lanes);
        Task pulse;
        var wait = LongestWait;
        lock (_gate)
        {
            pulse = _pulse.Task;
            if (EarliestOf(lanes) is { } earliest)
            {
                var left = earliest - _time.GetUtcNow();
                wait = left < wait ? left : wait;
            }
        }

        if (wait <= TimeSpan.Zero)
        {
            return;
        }

        using var ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(pulse, Task.Delay(wait, _time, ended.Token));
        await ended.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// How long the longest expected job of some lanes is overdue: their workers are all busy, or none works.
    /// </summary>
    /// <param name="lanes">The lanes.</param>
    /// <returns>The time; none when nothing is overdue.</returns>
    public TimeSpan FindDelay(params IReadOnlyList<JobLane> lanes)
    {
        ArgumentNullException.ThrowIfNull(lanes);
        lock (_gate)
        {
            var late = EarliestOf(lanes) is { } earliest ? _time.GetUtcNow() - earliest : TimeSpan.Zero;
            return late > TimeSpan.Zero ? late : TimeSpan.Zero;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _subscription?.Dispose();

    /// <summary>
    /// Makes a pulse.
    /// </summary>
    /// <returns>The pulse.</returns>
    private static TaskCompletionSource NewPulse() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Expects jobs of every lane at once.
    /// </summary>
    /// <param name="organizationIds">The organizations.</param>
    private void ExpectNow(IReadOnlyList<Guid> organizationIds)
    {
        foreach (var id in organizationIds)
        {
            foreach (var lane in Enum.GetValues<JobLane>())
            {
                Expect(id, lane, TimeSpan.Zero);
            }
        }
    }

    /// <summary>
    /// When the first job of some lanes is expected; called under the lock.
    /// </summary>
    /// <param name="lanes">The lanes.</param>
    /// <returns>The moment, or <see langword="null"/> when none is.</returns>
    private DateTimeOffset? EarliestOf(IReadOnlyList<JobLane> lanes)
    {
        DateTimeOffset? earliest = null;
        foreach (var (key, due) in _due)
        {
            if (lanes.Contains(key.Lane) && (earliest is null || due < earliest))
            {
                earliest = due;
            }
        }

        return earliest;
    }

    /// <summary>
    /// Takes the next due organization of a lane: the first one after the one served last.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The organization, or <see langword="null"/>.</returns>
    private (Guid Organization, JobLane Lane)? TakeOf(JobLane lane, DateTimeOffset now)
    {
        var due = _due.Where(d => d.Key.Lane == lane && d.Value <= now).Select(static d => d.Key.Organization).Order().ToList();
        if (due.Count == 0)
        {
            return null;
        }

        var last = _served.GetValueOrDefault(lane);
        var next = due.Find(id => id.CompareTo(last) > 0);
        if (next == Guid.Empty)
        {
            next = due[0];
        }

        _served[lane] = next;
        _due.Remove((next, lane));
        return (next, lane);
    }

    /// <summary>
    /// Wakes the waiting workers.
    /// </summary>
    private void Pulse()
    {
        _pulse.TrySetResult();
        _pulse = NewPulse();
    }
}
