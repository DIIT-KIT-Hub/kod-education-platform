using System.Diagnostics;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What one check of a PDF may still spend (<see cref="PdfLimits"/>): its deadline, the values it builds and the bytes
/// it inflates. Every loop of the reading calls <see cref="Step"/>, so the deadline holds whatever the input.
/// </summary>
/// <param name="limits">The limits.</param>
internal sealed class PdfBudget(PdfLimits limits)
{
    /// <summary>
    /// How many steps pass between two looks at the clock.
    /// </summary>
    private const int StepsPerClockCheck = 1024;

    /// <summary>
    /// The moment the check must end, in <see cref="Stopwatch"/> ticks.
    /// </summary>
    private readonly long _deadline = Stopwatch.GetTimestamp() + (long)(limits.Deadline.TotalSeconds * Stopwatch.Frequency);

    /// <summary>
    /// The steps taken.
    /// </summary>
    private long _steps;

    /// <summary>
    /// The values built.
    /// </summary>
    private long _values;

    /// <summary>
    /// The bytes inflated.
    /// </summary>
    private long _decoded;

    /// <summary>
    /// Gets the limits.
    /// </summary>
    public PdfLimits Limits => limits;

    /// <summary>
    /// Counts a step of work and refuses the check once its deadline has passed.
    /// </summary>
    public void Step()
    {
        if (++_steps % StepsPerClockCheck == 0 && Stopwatch.GetTimestamp() > _deadline)
        {
            throw PdfStructureException.Limit("The check took longer than its deadline.");
        }
    }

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
}
