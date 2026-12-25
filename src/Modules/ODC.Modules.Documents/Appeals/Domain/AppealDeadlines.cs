using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The legal deadlines of appeals, in Kyiv days. The rules come from the laws on citizens' appeals and on access to public
/// information; the organization checks them against the law in force.
/// <list type="bullet">
/// <item>An appeal (the law on citizens' appeals): one calendar month from its registration, 15 days when it needs no
/// additional study, 45 days in all once it is extended; sent on to another body within 5 days.</item>
/// <item>A request for information (the law on access to public information): 5 working days from its receipt, the day after
/// it is the first one; 48 hours from the receipt for an urgent one; 20 working days in all once it is extended; sent on
/// within 5 working days.</item>
/// </list>
/// Days that are not working ones move no deadline counted in calendar days.
/// </summary>
public static class AppealDeadlines
{
    /// <summary>
    /// The deadline of an appeal in calendar months.
    /// </summary>
    public const int Months = 1;

    /// <summary>
    /// The deadline of an appeal that needs no additional study, in calendar days.
    /// </summary>
    public const int SimpleDays = 15;

    /// <summary>
    /// The longest work on an extended appeal, in calendar days from its registration.
    /// </summary>
    public const int LongestDays = 45;

    /// <summary>
    /// How soon after its receipt an appeal is sent on: calendar days, working ones for a request.
    /// </summary>
    public const int RedirectDays = 5;

    /// <summary>
    /// The deadline of a request, in working days.
    /// </summary>
    public const int RequestDays = 5;

    /// <summary>
    /// The deadline of an urgent request, in hours.
    /// </summary>
    public const int UrgentHours = 48;

    /// <summary>
    /// The longest work on an extended request, in working days from its receipt.
    /// </summary>
    public const int LongestRequestDays = 20;

    /// <summary>
    /// The deadline of an appeal as it is registered.
    /// </summary>
    /// <param name="terms">What it is counted from.</param>
    /// <param name="registeredOn">The Kyiv day of the registration.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The deadline.</returns>
    public static AppealDeadline Of(AppealTerms terms, DateOnly registeredOn, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(calendar);
        if (terms is { IsInformationRequest: true, IsUrgent: true, ReceivedAt: { } received })
        {
            var at = received.ToUniversalTime().AddHours(UrgentHours);
            return new AppealDeadline(DeadlineRules.DayOf(at), at);
        }

        if (terms.IsInformationRequest)
        {
            return EndOf(calendar.After(terms.ReceivedOn, RequestDays));
        }

        return EndOf(terms.IsSimple ? registeredOn.AddDays(SimpleDays) : registeredOn.AddMonths(Months));
    }

    /// <summary>
    /// The last day the deadline may be extended to.
    /// </summary>
    /// <param name="kind">What the appeal is.</param>
    /// <param name="receivedOn">The Kyiv day of its receipt.</param>
    /// <param name="registeredOn">The Kyiv day of its registration.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The day.</returns>
    public static DateOnly LongestOf(AppealKind kind, DateOnly receivedOn, DateOnly registeredOn, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return kind == AppealKind.InformationRequest ? calendar.After(receivedOn, LongestRequestDays) : registeredOn.AddDays(LongestDays);
    }

    /// <summary>
    /// The last day an appeal may be sent on to another body.
    /// </summary>
    /// <param name="kind">What the appeal is.</param>
    /// <param name="receivedOn">The Kyiv day of its receipt.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The day.</returns>
    public static DateOnly RedirectBy(AppealKind kind, DateOnly receivedOn, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return kind == AppealKind.InformationRequest ? calendar.After(receivedOn, RedirectDays) : receivedOn.AddDays(RedirectDays);
    }

    /// <summary>
    /// The deadline at the end of a Kyiv day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The deadline.</returns>
    public static AppealDeadline EndOf(DateOnly day) => new(day, DeadlineRules.EndOf(day));

    /// <summary>
    /// The moment of a Kyiv day and time. A time the clocks skip in spring is the one an hour later; of the two an hour is
    /// repeated in autumn the earlier one counts, so a deadline never comes later than it should.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="time">The time of the clock.</param>
    /// <returns>The moment in UTC.</returns>
    public static DateTimeOffset MomentOf(DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (KyivTime.Zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        var offset = KyivTime.Zone.IsAmbiguousTime(local)
            ? KyivTime.Zone.GetAmbiguousTimeOffsets(local).Max()
            : KyivTime.Zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
}
