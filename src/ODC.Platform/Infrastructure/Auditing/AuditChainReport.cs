namespace ODC.Platform.Infrastructure.Auditing;

/// <summary>
/// What a verification of a trail's chain found (<see cref="AuditChain.VerifyAsync"/>).
/// </summary>
/// <param name="trail">The trail.</param>
/// <param name="full">Whether it verified from the start and looked for entries outside the chain.</param>
public sealed class AuditChainReport(string trail, bool full)
{
    /// <summary>
    /// The breaks described (at most <see cref="AuditChain.DescribedBreaks"/>).
    /// </summary>
    private readonly List<string> _breaks = [];

    /// <summary>
    /// Gets the trail.
    /// </summary>
    public string Trail { get; } = trail;

    /// <summary>
    /// Gets a value indicating whether it verified from the start.
    /// </summary>
    public bool Full { get; } = full;

    /// <summary>
    /// Gets the breaks described.
    /// </summary>
    public IReadOnlyList<string> Breaks => _breaks;

    /// <summary>
    /// Gets the number of breaks found.
    /// </summary>
    public int BreakCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the chain is whole.
    /// </summary>
    public bool IsWhole => BreakCount == 0;

    /// <summary>
    /// Gets the number of the link the verification started after.
    /// </summary>
    public long Start { get; internal set; }

    /// <summary>
    /// Gets the number of the last link.
    /// </summary>
    public long HeadSequence { get; internal set; }

    /// <summary>
    /// Gets the hash of the last link.
    /// </summary>
    public byte[] HeadHash { get; internal set; } = AuditChain.Beginning;

    /// <summary>
    /// Gets the number of links checked.
    /// </summary>
    public long Checked { get; internal set; }

    /// <summary>
    /// Gets the number of the trail's checkpoints.
    /// </summary>
    public int Checkpoints { get; internal set; }

    /// <summary>
    /// Gets the number of entries outside the chain (a full verification only).
    /// </summary>
    public long Unchained { get; internal set; }

    /// <summary>
    /// Gets the checkpoints the key sealed since the operator last accepted the trail.
    /// </summary>
    public IReadOnlyList<AuditCheckpoint> Sealed { get; internal set; } = [];

    /// <summary>
    /// Gets the checkpoints the copies outside the database hold.
    /// </summary>
    public IReadOnlySet<Guid> Anchored { get; internal set; } = new HashSet<Guid>();

    /// <summary>
    /// The breaks in one text (for the audit entry and the log).
    /// </summary>
    /// <returns>The text.</returns>
    public string Describe()
        => BreakCount <= _breaks.Count ? string.Join("; ", _breaks) : $"{string.Join("; ", _breaks)}; and {BreakCount - _breaks.Count} more";

    /// <summary>
    /// Records a break.
    /// </summary>
    /// <param name="description">What is wrong.</param>
    internal void Break(string description)
    {
        BreakCount++;
        if (_breaks.Count < AuditChain.DescribedBreaks)
        {
            _breaks.Add(description);
        }
    }
}
