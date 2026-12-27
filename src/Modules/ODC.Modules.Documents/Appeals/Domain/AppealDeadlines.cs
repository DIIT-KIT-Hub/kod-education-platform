using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The legal deadlines of appeals, in Kyiv days. The rules come from the laws on citizens' appeals and on access to public
/// information; the organization checks them against the law in force.
/// <list type="bullet">
/// <item>An appeal (the law on citizens' appeals, article 20): one calendar month from the day it came in, 15 days when
/// it needs no additional study, 45 days in all once it is extended; sent on to another body within 5 days (article 7).
/// The law counts from the receipt, never from the registration: an appeal registered a day late has a day less.</item>
/// <item>A request for information (the law on access to public information): 5 working days from its receipt, the day after
/// it is the first one; 48 hours from the receipt for an urgent one; 20 working days in all once it is extended; sent on
/// within 5 working days. The law on requests names no number of days for sending one on (article 22, part 3): that limit is
/// the cabinet's own safeguard, so the answer is not forgotten meanwhile.</item>
/// <item>An appeal drawn up improperly is returned within 10 days (the law on citizens' appeals, article 5, part 8), one that lacks
/// data for a decision within 5 (article 7, part 3). A request is never returned.</item>
/// <item>The person who asked for information is told in writing of an extension within the same 5 working days (the law on access
/// to public information, article 20, part 4).</item>
/// </list>
/// Days that are not working ones move no deadline counted in calendar days. The laws (No. 393/96-ВР and No. 2939-VI) were read
/// on 2026-12-26. To be reviewed by a lawyer: whether a last day nobody works moves to the next working one, whether 10 and 5
/// days are divided between the two reasons of a return exactly so, whether a request may be extended twice and an urgent one
/// at all (<c>docs/reviews/2026-12-26-appeals-legal-check.md</c>, section 4). Until then the earlier day counts.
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
    /// The longest work on an extended appeal, in calendar days from its receipt.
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
    /// How soon after its receipt an improperly drawn up appeal is returned, in calendar days.
    /// </summary>
    public const int ImproperReturnDays = 10;

    /// <summary>
    /// How soon after its receipt an appeal that lacks data for a decision is returned, in calendar days.
    /// </summary>
    public const int IncompleteReturnDays = 5;

    /// <summary>
    /// The deadline of an appeal as it is registered.
    /// </summary>
    /// <param name="terms">What it is counted from.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The deadline.</returns>
    public static AppealDeadline Of(AppealTerms terms, WorkCalendar calendar)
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

        return EndOf(terms.IsSimple ? terms.ReceivedOn.AddDays(SimpleDays) : terms.ReceivedOn.AddMonths(Months));
    }

    /// <summary>
    /// The last day the deadline may be extended to.
    /// </summary>
    /// <param name="kind">What the appeal is.</param>
    /// <param name="receivedOn">The Kyiv day of its receipt.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The day.</returns>
    public static DateOnly LongestOf(AppealKind kind, DateOnly receivedOn, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        return kind == AppealKind.InformationRequest ? calendar.After(receivedOn, LongestRequestDays) : receivedOn.AddDays(LongestDays);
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
    /// How soon after its receipt an appeal is returned, in calendar days.
    /// </summary>
    /// <param name="reason">Why it is returned.</param>
    /// <returns>The days.</returns>
    public static int ReturnDaysOf(AppealReturnReason reason) => reason == AppealReturnReason.Improper ? ImproperReturnDays : IncompleteReturnDays;

    /// <summary>
    /// The last day an appeal is returned to its applicant in time.
    /// </summary>
    /// <param name="reason">Why it is returned.</param>
    /// <param name="receivedOn">The Kyiv day of its receipt.</param>
    /// <returns>The day.</returns>
    public static DateOnly ReturnBy(AppealReturnReason reason, DateOnly receivedOn) => receivedOn.AddDays(ReturnDaysOf(reason));

    /// <summary>
    /// The last day the person who asked for information is told of an extension: the day an ordinary request is answered by.
    /// </summary>
    /// <param name="terms">What the deadline is counted from.</param>
    /// <param name="calendar">The working days.</param>
    /// <returns>The day; nothing for an appeal and for an urgent request, which is not extended.</returns>
    public static DateOnly? ExtensionNoticeBy(AppealTerms terms, WorkCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(calendar);
        return terms is { IsInformationRequest: true, IsUrgent: false } ? calendar.After(terms.ReceivedOn, RequestDays) : null;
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
