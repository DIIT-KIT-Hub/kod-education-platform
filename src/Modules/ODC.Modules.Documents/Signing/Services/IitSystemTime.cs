using System.Runtime.InteropServices;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The Windows <c>SYSTEMTIME</c> the IIT library uses on every system: eight 16-bit words.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct IitSystemTime
{
    /// <summary>
    /// The year.
    /// </summary>
    public ushort Year;

    /// <summary>
    /// The month (1–12).
    /// </summary>
    public ushort Month;

    /// <summary>
    /// The day of the week (0 = Sunday).
    /// </summary>
    public ushort DayOfWeek;

    /// <summary>
    /// The day of the month.
    /// </summary>
    public ushort Day;

    /// <summary>
    /// The hour.
    /// </summary>
    public ushort Hour;

    /// <summary>
    /// The minute.
    /// </summary>
    public ushort Minute;

    /// <summary>
    /// The second.
    /// </summary>
    public ushort Second;

    /// <summary>
    /// The milliseconds.
    /// </summary>
    public ushort Milliseconds;
}
