namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The limits of reading a PDF on the server (review R3-T02): a PDF arrives from anyone with <c>signing.use</c> or a
/// signing turn, so nothing in it may take the server's stack, memory or time. Real documents and signatures stay far
/// below every limit; one beyond it is refused as too complex (400), never read further.
/// </summary>
internal sealed record PdfLimits
{
    /// <summary>
    /// Gets the limits the server uses.
    /// </summary>
    public static PdfLimits Default { get; } = new();

    /// <summary>
    /// Gets how deep arrays and dictionaries may nest (real documents nest a handful of levels).
    /// </summary>
    public int MaxDepth { get; init; } = 64;

    /// <summary>
    /// Gets how many items one array or dictionary the server builds may hold.
    /// </summary>
    public int MaxContainerItems { get; init; } = 100_000;

    /// <summary>
    /// Gets how many values one check may build in memory (the objects it compares; the scan of a whole document for
    /// its references builds none).
    /// </summary>
    public long MaxValues { get; init; } = 1_000_000;

    /// <summary>
    /// Gets how many cross-reference entries a file may have.
    /// </summary>
    public int MaxObjects { get; init; } = 2_000_000;

    /// <summary>
    /// Gets how many cross-reference sections (revisions) a file may have.
    /// </summary>
    public int MaxSections { get; init; } = 1_024;

    /// <summary>
    /// Gets how many bytes one object or cross-reference stream may inflate to.
    /// </summary>
    public long MaxStreamBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>
    /// Gets how many bytes all the streams one check inflates may come to.
    /// </summary>
    public long MaxDecodedBytes { get; init; } = 128L * 1024 * 1024;

    /// <summary>
    /// Gets how long one check may work.
    /// </summary>
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets how many checks run at once (each is CPU work on a request's thread).
    /// </summary>
    public int Concurrency { get; init; } = Math.Max(2, Environment.ProcessorCount / 2);

    /// <summary>
    /// Gets how long a check waits for its turn before the server answers "busy".
    /// </summary>
    public TimeSpan QueueWait { get; init; } = TimeSpan.FromSeconds(10);
}
