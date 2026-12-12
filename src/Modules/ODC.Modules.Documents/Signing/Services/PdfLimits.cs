namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The limits of reading a PDF on the server (review R3-T02): a PDF arrives from anyone with <c>signing.use</c> or a
/// signing turn, so nothing in it may take the server's stack, memory or time. Real documents and signatures stay far
/// below every limit; one beyond it is refused as too complex (400), never read further.
/// <para>
/// Every limit holds for the whole check (all its readings of the file together), never for one reading or one section,
/// and what a check keeps in memory is counted once more against <see cref="MaxMemoryBytes"/> (review R3-W04: the limits
/// of one kind added up to hundreds of megabytes): the values it builds (an estimate of their objects), the bytes of
/// its strings and names, the bytes it inflates, the cross-reference entries its readings keep, the offsets it sorts and
/// the numbers its reference scans count. Beside the file itself, one check therefore holds at most
/// <see cref="MaxMemoryBytes"/> (128 MB) of what it reads, and the server at most <see cref="Concurrency"/> times that.
/// </para>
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
    /// Gets how many object numbers a file may name in all its cross-reference sections together (and one section or
    /// object stream may list): the reader keeps one entry of 12 bytes per number, so a file costs at most a few tens
    /// of megabytes however its sections are written (review R3-Q01). A real document of thousands of pages names
    /// tens of thousands.
    /// </summary>
    public int MaxObjects { get; init; } = 500_000;

    /// <summary>
    /// Gets how many cross-reference entries one check may read in all its sections and readings together (the signed
    /// version is read again for every part of the check): a row costs time, not memory, and a cross-reference stream
    /// of one-byte rows packs millions into a few kilobytes (review R3-Q01).
    /// </summary>
    public long MaxXrefEntries { get; init; } = 4_000_000;

    /// <summary>
    /// Gets how many document time-stamps may follow a signature (PAdES B-LTA: one per renewal of the archive
    /// time-stamp, years apart; review R3-Q05). Each is a part of the check that reads the file again.
    /// </summary>
    public int MaxDocumentTimeStamps { get; init; } = 16;

    /// <summary>
    /// Gets how many cross-reference sections (revisions) a file may have.
    /// </summary>
    public int MaxSections { get; init; } = 1_024;

    /// <summary>
    /// Gets how many revisions the update that follows a signed version may have (review R3-W02: each revision is
    /// compared with the signed version, and their number was not bounded). A signer writes one revision; after it come
    /// at most one revision of validation data before each of <see cref="MaxDocumentTimeStamps"/> document time-stamps,
    /// the time-stamp's own and the validation data after the last one: 2 × 16 + 2, with a margin.
    /// </summary>
    public int MaxRevisions { get; init; } = 40;

    /// <summary>
    /// Gets how many references the scans of one check may count, in all its readings together (review R3-W04: the
    /// count had no limit of its own). The distinct numbers a reading counts are at most <see cref="MaxObjects"/>.
    /// </summary>
    public long MaxReferences { get; init; } = 4_000_000;

    /// <summary>
    /// Gets how many bytes one check may keep of what it reads (review R3-W04): the estimated size of the values it
    /// builds, the bytes of its strings, names and inflated data, the cross-reference entries, offsets and reference
    /// counts of its readings. The other limits bound each kind; this one bounds them together.
    /// </summary>
    public long MaxMemoryBytes { get; init; } = 128L * 1024 * 1024;

    /// <summary>
    /// Gets how many bytes one object or cross-reference stream may inflate to.
    /// </summary>
    public long MaxStreamBytes { get; init; } = 16L * 1024 * 1024;

    /// <summary>
    /// Gets how many bytes all the streams one check inflates may come to (cross-reference and object streams and the
    /// metadata: a page's content is never inflated), which bounds the decoded data a check holds.
    /// </summary>
    public long MaxDecodedBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>
    /// Gets how many bytes the strings and names one check builds may come to, counted by the length of their tokens
    /// before they are decoded (review R3-V01: <see cref="MaxValues"/> counts values, not bytes, so a few objects whose
    /// cross-reference entries point inside one another's literal strings made one 8 MB file build gigabytes of
    /// strings). Like <see cref="MaxDecodedBytes"/>, it bounds what a check holds; a signed document's strings (its
    /// signature values, its names and dates) come to kilobytes.
    /// </summary>
    public long MaxStringBytes { get; init; } = 64L * 1024 * 1024;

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
