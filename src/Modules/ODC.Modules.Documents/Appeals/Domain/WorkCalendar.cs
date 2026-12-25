namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The working days of the organization: every day but Saturday, Sunday and the days its keeper named
/// (<see cref="NonWorkingDay"/>).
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
}
