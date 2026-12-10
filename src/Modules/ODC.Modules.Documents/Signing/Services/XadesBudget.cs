using System.Diagnostics;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check of an XML signature may still spend (<see cref="XadesLimits"/>): the characters of a file, the nodes
/// it reads, the bytes it canonicalizes and the deadline of its current stage. Every loop of the reading calls
/// <see cref="Step"/>, so the deadline holds whatever the input; a limit passed throws <see cref="XadesLimitException"/>.
/// </summary>
/// <param name="limits">The limits.</param>
/// <param name="signedBytes">The bytes of the signed files (an enveloping signature may hold them).</param>
internal sealed class XadesBudget(XadesLimits limits, long signedBytes)
{
    /// <summary>
    /// How many steps pass between two looks at the clock.
    /// </summary>
    private const int StepsPerClockCheck = 256;

    /// <summary>
    /// The moment the current stage must end, in <see cref="Stopwatch"/> ticks (none before the first stage begins).
    /// </summary>
    private long _deadline = long.MaxValue;

    /// <summary>
    /// The steps taken.
    /// </summary>
    private long _steps;

    /// <summary>
    /// The nodes read.
    /// </summary>
    private long _nodes;

    /// <summary>
    /// The bytes canonicalized.
    /// </summary>
    private long _canonical;

    /// <summary>
    /// Gets the limits.
    /// </summary>
    public XadesLimits Limits => limits;

    /// <summary>
    /// Gets how many characters one XML file of the check may have.
    /// </summary>
    public long MaxCharacters => limits.MaxCharacters(signedBytes);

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
    {
        _deadline = Stopwatch.GetTimestamp() + (long)(limits.Deadline.TotalSeconds * Stopwatch.Frequency);
        _steps = 0;
    }

    /// <summary>
    /// Counts a step of work and refuses the check once the deadline of its stage has passed.
    /// </summary>
    public void Step()
    {
        if (++_steps % StepsPerClockCheck == 0 && Stopwatch.GetTimestamp() > _deadline)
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
    /// Counts canonicalized bytes and looks at the clock (a canonicalization is a long step).
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    public void Canonicalized(long bytes)
    {
        _canonical += bytes;
        if (_canonical > limits.MaxCanonicalBytes)
        {
            throw new XadesLimitException("Too many canonicalized bytes.");
        }

        if (Stopwatch.GetTimestamp() > _deadline)
        {
            throw new XadesLimitException("The check took longer than its deadline.");
        }
    }
}
