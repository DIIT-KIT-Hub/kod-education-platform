namespace ODC.Modules.Documents.Documents.Deadlines.Domain;

/// <summary>
/// The working days of the organization: every day but Saturday, Sunday and the days its keeper named
/// (<c>NonWorkingDay</c> of the citizens' appeals). The appeals and the resolutions count by it alike.
/// </summary>
/// <param name="nonWorkingDays">The named days.</param>
public sealed class WorkCalendar(IEnumerable<DateOnly> nonWorkingDays)
{
    /// <summary>
    /// The named days.
    /// </summary>
    private readonly HashSet<DateOnly> _nonWorkingDays = [.. nonWorkingDays];

    /// <summary>
    /// Whether people work on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>Whether they do.</returns>
    public bool IsWorking(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_nonWorkingDays.Contains(day);

    /// <summary>
    /// The last of so many working days after a day; the day itself is not counted.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="count">How many working days.</param>
    /// <returns>The last of them.</returns>
    public DateOnly After(DateOnly day, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        while (count > 0)
        {
            day = day.AddDays(1);
            if (IsWorking(day))
            {
                count--;
            }
        }

        return day;
    }

    /// <summary>
    /// The last working day not later than a day: when a deadline ends on a day nobody works, what is due is done by it.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The day itself when people work on it, else the last working day before it.</returns>
    public DateOnly OnOrBefore(DateOnly day)
    {
        while (!IsWorking(day))
        {
            day = day.AddDays(-1);
        }

        return day;
    }

    /// <summary>
    /// How many working days there are after a day up to another one; the first day itself is not counted, the last one is.
    /// It is the reverse of <see cref="After"/>: so many working days after the first day the last one comes, or the working
    /// day before it.
    /// </summary>
    /// <param name="day">The first day.</param>
    /// <param name="until">The last day.</param>
    /// <returns>The number; none when the last day is not after the first one.</returns>
    public int Between(DateOnly day, DateOnly until)
    {
        var count = 0;
        while (day < until)
        {
            day = day.AddDays(1);
            if (IsWorking(day))
            {
                count++;
            }
        }

        return count;
    }
}
