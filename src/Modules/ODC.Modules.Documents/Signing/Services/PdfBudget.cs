using System.Diagnostics;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check of a PDF may still spend (<see cref="PdfLimits"/>): its deadline, the values it builds, the bytes of
/// the strings and names it builds, the bytes it inflates, the cross-reference entries it reads, the references its
/// scans count and, over all of these, the memory it keeps (review R3-W04: an estimate of what each kind costs, counted
/// against <see cref="PdfLimits.MaxMemoryBytes"/>, so the limits of every kind together stay bounded). Work is counted in
/// units — a step of a loop, or the bytes a scan passes over (a comment, a string, a run of inflated data, a
/// predictor's rows) — and the clock is read every few thousand units, so no single pass runs long past the deadline
/// whatever its input (review R3-Q02: the clock used to be read only every 1024 steps, however many bytes each step
/// scanned). It also keeps what the check has read of its file (<see cref="Objects"/>), so reading the file again up
/// to another length builds no object twice (review R3-V01).
/// </summary>
/// <param name="limits">The limits.</param>
internal sealed class PdfBudget(PdfLimits limits)
{
    /// <summary>
    /// The units a step of a loop counts for.
    /// </summary>
    private const long UnitsPerStep = 64;

    /// <summary>
    /// How many units pass between two looks at the clock (64 steps, or 16 KB scanned: microseconds of work).
    /// </summary>
    private const long UnitsPerClockCheck = 16 * 1024;

    /// <summary>
    /// The bytes a value built in memory is counted for: the object (its kind, number, name, bytes, items or entries)
    /// and its place in the array or dictionary holding it.
    /// </summary>
    private const long ValueBytes = 112;

    /// <summary>
    /// The bytes a cross-reference entry kept by number is counted for (12 bytes of entry, its key, hash and bucket).
    /// </summary>
    private const long EntryBytes = 32;

    /// <summary>
    /// The bytes a number counted by a reference scan is counted for (its key, count, hash and bucket).
    /// </summary>
    private const long CountBytes = 24;

    /// <summary>
    /// The moment the check must end, in <see cref="Stopwatch"/> ticks.
    /// </summary>
    private readonly long _deadline = Stopwatch.GetTimestamp() + (long)(limits.Deadline.TotalSeconds * Stopwatch.Frequency);

    /// <summary>
    /// The units of work done.
    /// </summary>
    private long _units;

    /// <summary>
    /// The units after which the clock is read next.
    /// </summary>
    private long _nextClockCheck = UnitsPerClockCheck;

    /// <summary>
    /// The values built.
    /// </summary>
    private long _values;

    /// <summary>
    /// The bytes inflated.
    /// </summary>
    private long _decoded;

    /// <summary>
    /// The bytes of the strings and names built.
    /// </summary>
    private long _strings;

    /// <summary>
    /// The cross-reference entries read.
    /// </summary>
    private long _xrefEntries;

    /// <summary>
    /// The references counted.
    /// </summary>
    private long _references;

    /// <summary>
    /// The bytes kept, as estimated.
    /// </summary>
    private long _memory;

    /// <summary>
    /// Gets the limits.
    /// </summary>
    public PdfLimits Limits => limits;

    /// <summary>
    /// Gets a value indicating whether the file is read as viewers read it where its writer broke a rule: only to find
    /// its words for the search, where nothing is decided by what is read. Scanners write such files (a table that
    /// begins at 1 with the free row of object 0, a trailer naming its information four times), and a check of a
    /// signature never reads this way.
    /// </summary>
    public bool Tolerant { get; init; }

    /// <summary>
    /// Gets the units of work counted so far: what the deadline is measured by between two looks at the clock.
    /// </summary>
    public long Units => _units;

    /// <summary>
    /// Gets the objects and object streams the check has read of its file.
    /// </summary>
    public PdfObjectCache Objects { get; } = new();

    /// <summary>
    /// Counts a step of work and refuses the check once its deadline has passed.
    /// </summary>
    public void Step() => Work(UnitsPerStep);

    /// <summary>
    /// Counts the bytes a scan passed over and refuses the check once its deadline has passed.
    /// </summary>
    /// <param name="count">The bytes.</param>
    public void Bytes(long count) => Work(Math.Max(count, 1));

    /// <summary>
    /// Counts a value built in memory.
    /// </summary>
    public void Value()
    {
        if (++_values > limits.MaxValues)
        {
            throw PdfStructureException.Limit("Too many values.");
        }

        Memory(ValueBytes);
    }

    /// <summary>
    /// Counts inflated bytes.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    public void Decoded(long bytes)
    {
        _decoded += bytes;
        if (_decoded > limits.MaxDecodedBytes)
        {
            throw PdfStructureException.Limit("Too many inflated bytes.");
        }

        Memory(bytes);
    }

    /// <summary>
    /// Counts the bytes of a string or a name about to be built (the length of its token, which its decoded bytes never
    /// exceed), before anything is allocated for it.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    public void Strings(long bytes)
    {
        _strings += bytes;
        if (_strings > limits.MaxStringBytes)
        {
            throw PdfStructureException.Limit("Too many bytes of strings.");
        }

        Memory(bytes);
    }

    /// <summary>
    /// Counts a cross-reference entry read, in any section of any reading of the check (review R3-Q01: the limit holds
    /// for the whole check, never one section at a time).
    /// </summary>
    public void XrefEntry()
    {
        if (++_xrefEntries > limits.MaxXrefEntries)
        {
            throw PdfStructureException.Limit("Too many cross-reference entries.");
        }

        Step();
    }

    /// <summary>
    /// Counts cross-reference entries a reading keeps by number (its merged entries, an update's current ones) against
    /// the memory of the check.
    /// </summary>
    /// <param name="count">How many.</param>
    public void EntriesKept(long count) => Memory(count * EntryBytes);

    /// <summary>
    /// Counts the offsets a reading sorts (four bytes each) against the memory of the check.
    /// </summary>
    /// <param name="count">How many.</param>
    public void OffsetsKept(long count) => Memory(count * sizeof(int));

    /// <summary>
    /// Counts a reference a scan meets (review R3-W04): every one against <see cref="PdfLimits.MaxReferences"/> for the
    /// whole check, a number it counts for the first time against the memory of the check.
    /// </summary>
    /// <param name="first">Whether the scan counts this number for the first time.</param>
    public void Reference(bool first)
    {
        if (++_references > limits.MaxReferences)
        {
            throw PdfStructureException.Limit("Too many references.");
        }

        if (first)
        {
            Memory(CountBytes);
        }
    }

    /// <summary>
    /// Counts bytes the check keeps against <see cref="PdfLimits.MaxMemoryBytes"/>.
    /// </summary>
    /// <param name="bytes">The bytes.</param>
    private void Memory(long bytes)
    {
        _memory += bytes;
        if (_memory > limits.MaxMemoryBytes)
        {
            throw PdfStructureException.Limit("The check keeps too much in memory.");
        }
    }

    /// <summary>
    /// Counts units of work and reads the clock when enough have passed since the last look.
    /// </summary>
    /// <param name="units">The units.</param>
    private void Work(long units)
    {
        _units += units;
        if (_units < _nextClockCheck)
        {
            return;
        }

        _nextClockCheck = _units + UnitsPerClockCheck;
        if (Stopwatch.GetTimestamp() > _deadline)
        {
            throw PdfStructureException.Limit("The check took longer than its deadline.");
        }
    }
}
