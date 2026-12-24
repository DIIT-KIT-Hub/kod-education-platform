using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Documents.Deadlines.Domain;

/// <summary>
/// How a deadline is counted: in whole calendar days of Kyiv time, to the end of the last one.
/// </summary>
public static class DeadlineRules
{
    /// <summary>
    /// The longest limit of a stage in days, and how far ahead a deadline may be moved.
    /// </summary>
    public const int MaxDays = 365;

    /// <summary>
    /// The Kyiv day of a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The day.</returns>
    public static DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).DateTime);

    /// <summary>
    /// The last second of a Kyiv day: shown as a date it is that day, not the next one.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The moment in UTC.</returns>
    public static DateTimeOffset EndOf(DateOnly day) => KyivTime.StartOfDay(day.AddDays(1)).AddSeconds(-1);

    /// <summary>
    /// The deadline of a stage that opened at a moment: the end of the last of its days, the day it opened not counted.
    /// </summary>
    /// <param name="opened">When the stage opened.</param>
    /// <param name="days">Its limit in days.</param>
    /// <returns>The moment in UTC.</returns>
    public static DateTimeOffset After(DateTimeOffset opened, int days) => EndOf(DayOf(opened).AddDays(days));
}
