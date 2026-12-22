namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// Runs the server's work on XML signatures — reading a XAdES file or an ASiC container's signatures and manifests,
/// then verifying the digests and the value — with bounded concurrency and a budget per check (review R3-Q03, like the
/// PDF's <see cref="PdfInspection"/>): at most <see cref="XadesLimits.Concurrency"/> stages run at once, a stage waits at
/// most <see cref="XadesLimits.QueueWait"/> for its turn (then the server answers "busy") and works at most
/// <see cref="XadesLimits.Deadline"/>. The calls to the provider's library and the trust checks happen between the
/// stages, outside the gate.
/// </summary>
/// <param name="limits">The limits.</param>
/// <param name="gate">Bounds how many stages run at once (a test holds it to see a busy server).</param>
internal sealed class XadesInspection(XadesLimits limits, SemaphoreSlim gate) : IDisposable
{
    /// <summary>
    /// The bytes the transforms and digests of every check of this inspection counted.
    /// </summary>
    private long _processed;

    /// <summary>
    /// Initializes a new instance of the <see cref="XadesInspection"/> class with a gate of
    /// <see cref="XadesLimits.Concurrency"/> places.
    /// </summary>
    /// <param name="limits">The limits.</param>
    public XadesInspection(XadesLimits limits)
        : this(limits, new SemaphoreSlim(limits.Concurrency, limits.Concurrency))
    {
    }

    /// <summary>
    /// Gets the bytes the transforms and digests of every check of this inspection counted (what the server's XML checks
    /// cost, by work rather than time: review R7-Y04 measures a refusal by it, never by a clock that a loaded machine
    /// slows down).
    /// </summary>
    public long ProcessedBytes => Interlocked.Read(ref _processed);

    /// <summary>
    /// Starts the budget of a check.
    /// </summary>
    /// <param name="signedBytes">The bytes of the signed files (an enveloping signature may hold them).</param>
    /// <returns>The budget.</returns>
    public XadesBudget Budget(long signedBytes) => new(limits, signedBytes, bytes => Interlocked.Add(ref _processed, bytes));

    /// <summary>
    /// Runs a stage of a check in its turn, within the budget.
    /// </summary>
    /// <typeparam name="T">What the stage gives.</typeparam>
    /// <param name="budget">The budget of the check.</param>
    /// <param name="stage">The stage.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended and, when it ran within the limits, what it gave.</returns>
    public async Task<(XadesCheck Check, T? Value)> RunAsync<T>(XadesBudget budget, Func<T> stage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentNullException.ThrowIfNull(stage);
        if (!await gate.WaitAsync(limits.QueueWait, cancellationToken))
        {
            return (XadesCheck.Busy, default);
        }

        try
        {
            budget.Begin();
            return (XadesCheck.Done, stage());
        }
        catch (XadesLimitException)
        {
            return (XadesCheck.TooComplex, default);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();
}
