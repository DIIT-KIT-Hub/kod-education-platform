using System.Diagnostics;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check of a PDF may still spend (<see cref="PdfLimits"/>): its deadline, the values it builds, the bytes it
/// inflates and the cross-reference entries it reads. Work is counted in units — a step of a loop, or the bytes a scan
/// passes over (a comment, a string, a run of inflated data, a predictor's rows) — and the clock is read every few
/// thousand units, so no single pass runs long past the deadline whatever its input (review R3-Q02: the clock used to
/// be read only every 1024 steps, however many bytes each step scanned).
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
    /// The cross-reference entries read.
    /// </summary>
    private long _xrefEntries;

    /// <summary>
    /// Gets the limits.
    /// </summary>
    public PdfLimits Limits => limits;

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
