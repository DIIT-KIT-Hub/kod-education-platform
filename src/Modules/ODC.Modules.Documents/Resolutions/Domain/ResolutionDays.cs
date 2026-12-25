using ODC.Modules.Documents.Documents.Deadlines.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// How the last day of a resolution is told in working days, for the card, the lists, the export and the reminders alike.
/// </summary>
internal static class ResolutionDays
{
    /// <summary>
    /// Counts the working days left to the last day; of a resolution that is overdue those since it, and of one executed late
    /// those it was late by. A last day that ended before a weekend gives none on the weekend, though it is over.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <param name="calendar">The working days of the organization.</param>
    /// <returns>The number; <see langword="null"/> without a last day, once called off and once executed in time.</returns>
    public static int? Of(Resolution resolution, DateOnly today, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        ArgumentNullException.ThrowIfNull(calendar);
        if (resolution.DueOn is not { } dueOn || resolution.State == ResolutionState.Cancelled)
        {
            return null;
        }

        if (resolution.ExecutedOn is { } executed)
        {
            return executed > dueOn ? calendar.Between(dueOn, executed) : null;
        }

        return today > dueOn ? calendar.Between(dueOn, today) : calendar.Between(today, dueOn);
    }
}
