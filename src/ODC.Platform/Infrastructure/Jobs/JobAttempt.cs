namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// One attempt of a job: its cancellation token and the first reason it was broken off for.
/// </summary>
internal sealed class JobAttempt : IDisposable
{
    /// <summary>
    /// Breaks the work off.
    /// </summary>
    private readonly CancellationTokenSource _source = new();

    /// <summary>
    /// Ends when the attempt lasted too long.
    /// </summary>
    private readonly CancellationTokenSource _deadline;

    /// <summary>
    /// The registration of the worker's stop.
    /// </summary>
    private readonly CancellationTokenRegistration _stop;

    /// <summary>
    /// The registration of the deadline.
    /// </summary>
    private readonly CancellationTokenRegistration _late;

    /// <summary>
    /// The first reason, as a number.
    /// </summary>
    private int _interruption;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobAttempt"/> class.
    /// </summary>
    /// <param name="longest">How long it may last.</param>
    /// <param name="time">The clock.</param>
    /// <param name="stopping">The stop of the worker.</param>
    public JobAttempt(TimeSpan longest, TimeProvider time, CancellationToken stopping)
    {
        _deadline = new CancellationTokenSource(longest, time);
        _late = _deadline.Token.Register(() => Interrupt(JobInterruption.TimedOut));
        _stop = stopping.Register(() => Interrupt(JobInterruption.Released));
    }

    /// <summary>
    /// Gets the token of the work.
    /// </summary>
    public CancellationToken Token => _source.Token;

    /// <summary>
    /// Gets why it was broken off.
    /// </summary>
    public JobInterruption Interruption => (JobInterruption)Volatile.Read(ref _interruption);

    /// <summary>
    /// Breaks the work off; the first reason stays.
    /// </summary>
    /// <param name="reason">The reason.</param>
    public void Interrupt(JobInterruption reason)
    {
        if (Interlocked.CompareExchange(ref _interruption, (int)reason, (int)JobInterruption.None) == (int)JobInterruption.None)
        {
            _source.Cancel();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stop.Dispose();
        _late.Dispose();
        _deadline.Dispose();
        _source.Dispose();
    }
}
