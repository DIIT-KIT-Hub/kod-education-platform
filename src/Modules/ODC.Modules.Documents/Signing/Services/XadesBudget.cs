using System.Diagnostics;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check of an XML signature may still spend (<see cref="XadesLimits"/>): the characters of a file, the nodes
/// it reads, the bytes its transforms and digests process and the deadline of its current stage. Every loop of the
/// reading calls <see cref="Step"/> and every transform, decoding or digest counts its bytes with
/// <see cref="Processed"/>; both look at the clock each time (review R3-V02: a look every few hundred steps let a
/// signature of a few hundred references to one huge object work far past its deadline), so the deadline holds whatever
/// the shape of the input. A limit passed throws <see cref="XadesLimitException"/>.
/// </summary>
/// <param name="limits">The limits.</param>
/// <param name="signedBytes">The bytes of the signed files (an enveloping signature may hold them).</param>
/// <param name="spent">Told of every byte counted by <see cref="Processed"/> (the total of the server's XML checks:
/// <see cref="XadesInspection.ProcessedBytes"/>), or <see langword="null"/>.</param>
internal sealed class XadesBudget(XadesLimits limits, long signedBytes, Action<long>? spent = null)
{
    /// <summary>
    /// The moment the current stage must end, in <see cref="Stopwatch"/> ticks (none before the first stage begins).
    /// </summary>
    private long _deadline = long.MaxValue;

    /// <summary>
    /// The nodes read.
    /// </summary>
    private long _nodes;

    /// <summary>
    /// The bytes the transforms and digests processed.
    /// </summary>
    private long _processed;

    /// <summary>
    /// Gets the limits.
    /// </summary>
    public XadesLimits Limits => limits;

    /// <summary>
    /// Gets how many characters one XML file of the check may have.
    /// </summary>
    public long MaxCharacters => limits.MaxCharacters(signedBytes);

    /// <summary>
    /// Gets how many bytes the transforms and digests of the check may process.
    /// </summary>
    public long MaxProcessed => limits.MaxProcessed(signedBytes);

    /// <summary>
    /// Refuses more items of a kind than the limit allows.
    /// </summary>
    /// <param name="count">How many there are.</param>
    /// <param name="limit">How many may be.</param>
    /// <param name="what">What is counted.</param>
    public static void AtMost(int count, int limit, string what)
    {
        if (count > limit)
        {
            throw new XadesLimitException($"Too many {what}.");
        }
    }

    /// <summary>
    /// Starts a stage of the check: its deadline counts from now (a stage waits for its turn first,
    /// <see cref="XadesInspection"/>).
    /// </summary>
    public void Begin()
        => _deadline = Stopwatch.GetTimestamp() + (long)(limits.Deadline.TotalSeconds * Stopwatch.Frequency);

    /// <summary>
    /// Counts a step of work and refuses the check once the deadline of its stage has passed (the clock is read every
    /// time: it costs a few nanoseconds, far less than any step).
    /// </summary>
    public void Step()
    {
        if (Stopwatch.GetTimestamp() > _deadline)
        {
            throw new XadesLimitException("The check took longer than its deadline.");
        }
    }

    /// <summary>
    /// Counts nodes read.
    /// </summary>
    /// <param name="count">How many.</param>
    public void Nodes(long count)
    {
        _nodes += count;
        if (_nodes > limits.MaxNodes)
        {
            throw new XadesLimitException("Too many nodes.");
        }
    }

    /// <summary>
    /// Counts bytes a transform or a digest processes — before the work when its size is known (a base64 text, the data
    /// hashed), as it goes otherwise (a canonical form, chunk by chunk) — and looks at the clock.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    public void Processed(long bytes)
    {
        var counted = Math.Max(0, bytes);
        _processed += counted;
        spent?.Invoke(counted);
        if (_processed > MaxProcessed)
        {
            throw new XadesLimitException("The transforms and digests processed too many bytes.");
        }

        Step();
    }
}
