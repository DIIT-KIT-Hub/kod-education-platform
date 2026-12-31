namespace ODC.Platform.Shared.Text;

/// <summary>
/// The time zone of the cabinet. Dates entered or shown in the interface are Kyiv dates; moments are stored in UTC.
/// </summary>
public static class KyivTime
{
    /// <summary>
    /// Gets the Kyiv time zone (with daylight saving time); UTC when the OS has no time zone data.
    /// </summary>
    public static TimeZoneInfo Zone { get; } = Resolve();

    /// <summary>
    /// Gets the Kyiv calendar day of a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The day.</returns>
    public static DateOnly DateOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone).DateTime);

    /// <summary>
    /// Gets the moment a Kyiv calendar day starts (00:00 local time), taking daylight saving time into account.
    /// </summary>
    /// <param name="date">The Kyiv date; any day of the calendar, since a filter of a list carries whatever was sent.</param>
    /// <returns>
    /// The moment in UTC; for a day at the very edge of the calendar, whose midnight in Kyiv lies outside it in UTC, the
    /// earliest or the latest moment there is.
    /// </returns>
    public static DateTimeOffset StartOfDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        var offset = Zone.GetUtcOffset(local);
        var ticks = local.Ticks - offset.Ticks;
        if (ticks < DateTime.MinValue.Ticks)
        {
            return DateTimeOffset.MinValue;
        }

        if (ticks > DateTime.MaxValue.Ticks)
        {
            return DateTimeOffset.MaxValue;
        }

        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    /// <summary>
    /// Gets the moment the Kyiv calendar day after a day starts: the end of a period "to that day inclusive".
    /// </summary>
    /// <param name="date">The Kyiv date; any day of the calendar.</param>
    /// <returns>The moment in UTC; after the last day of the calendar, the latest moment there is.</returns>
    public static DateTimeOffset StartOfNextDay(DateOnly date) =>
        date == DateOnly.MaxValue ? DateTimeOffset.MaxValue : StartOfDay(date.AddDays(1));

    /// <summary>
    /// Gets the moment the Kyiv calendar month of a moment starts (its first day, 00:00 local time).
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The moment in UTC.</returns>
    public static DateTimeOffset StartOfMonth(DateTimeOffset moment)
    {
        var local = TimeZoneInfo.ConvertTime(moment, Zone);
        return StartOfDay(new DateOnly(local.Year, local.Month, 1));
    }

    /// <summary>
    /// Finds the Kyiv time zone on any OS (IANA and Windows identifiers).
    /// </summary>
    /// <returns>The time zone.</returns>
    private static TimeZoneInfo Resolve()
    {
        foreach (var id in (string[])["Europe/Kyiv", "Europe/Kiev", "FLE Standard Time"])
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            {
                return zone;
            }
        }

        return TimeZoneInfo.Utc;
    }
}
