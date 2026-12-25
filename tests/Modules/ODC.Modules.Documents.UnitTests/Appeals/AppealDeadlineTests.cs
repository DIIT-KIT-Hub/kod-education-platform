using System.Globalization;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The legal deadlines of appeals and information requests, in Kyiv days.
/// </summary>
public sealed class AppealDeadlineTests
{
    /// <summary>
    /// A calendar without holidays: only weekends are free.
    /// </summary>
    private static readonly WorkCalendar Plain = new([]);

    /// <summary>
    /// The day of registration, a Wednesday.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Theory]
    [InlineData("2026-10-21", "2026-11-21")]
    [InlineData("2027-01-31", "2027-02-28")]
    [InlineData("2028-01-31", "2028-02-29")]
    [InlineData("2028-02-29", "2028-03-29")]
    [InlineData("2027-03-31", "2027-04-30")]
    [InlineData("2026-12-31", "2027-01-31")]
    public void An_appeal_is_answered_within_a_calendar_month_of_its_registration(string registered, string due)
    {
        foreach (var kind in new[] { AppealKind.Proposal, AppealKind.Statement, AppealKind.Complaint })
        {
            var deadline = AppealDeadlines.Of(new AppealTerms(kind, Day(registered).AddDays(-3)), Day(registered), Plain);
            Assert.Equal(Day(due), deadline.Day);
        }
    }

    [Fact]
    public void A_deadline_ends_with_its_last_day_in_Kyiv_in_winter_and_in_summer()
    {
        var winter = AppealDeadlines.Of(new AppealTerms(AppealKind.Statement, Today), Today, Plain);
        var summer = AppealDeadlines.Of(new AppealTerms(AppealKind.Statement, Day("2027-05-10")), Day("2027-05-10"), Plain);

        Assert.Equal(new DateTimeOffset(2026, 11, 21, 21, 59, 59, TimeSpan.Zero), winter.At);
        Assert.Equal(new DateTimeOffset(2027, 6, 10, 20, 59, 59, TimeSpan.Zero), summer.At);
    }

    [Fact]
    public void An_appeal_that_needs_no_study_is_answered_within_fifteen_days()
    {
        var deadline = AppealDeadlines.Of(new AppealTerms(AppealKind.Complaint, Today.AddDays(-1), IsSimple: true), Today, Plain);

        Assert.Equal(Day("2026-11-05"), deadline.Day);
    }

    [Theory]
    [InlineData("2026-10-21", "2026-10-28")]
    [InlineData("2026-10-23", "2026-10-30")]
    [InlineData("2026-10-24", "2026-10-30")]
    [InlineData("2026-10-25", "2026-10-30")]
    [InlineData("2026-12-29", "2027-01-05")]
    public void A_request_is_answered_within_five_working_days_after_the_day_it_came(string received, string due)
    {
        // The day of registration decides nothing.
        var deadline = AppealDeadlines.Of(new AppealTerms(AppealKind.InformationRequest, Day(received)), Day(received).AddDays(2), Plain);

        Assert.Equal(Day(due), deadline.Day);
    }

    [Fact]
    public void A_day_nobody_works_moves_the_deadline_of_a_request_only_when_it_is_a_weekday_within_it()
    {
        var terms = new AppealTerms(AppealKind.InformationRequest, Today);

        Assert.Equal(Day("2026-10-29"), AppealDeadlines.Of(terms, Today, new WorkCalendar([Day("2026-10-26")])).Day);
        Assert.Equal(Day("2026-10-30"), AppealDeadlines.Of(terms, Today, new WorkCalendar([Day("2026-10-26"), Day("2026-10-28")])).Day);
        Assert.Equal(Day("2026-10-28"), AppealDeadlines.Of(terms, Today, new WorkCalendar([Day("2026-10-24"), Today])).Day);
    }

    [Fact]
    public void A_holiday_moves_no_deadline_of_an_appeal()
    {
        var calendar = new WorkCalendar([Day("2026-11-20"), Day("2026-11-21")]);

        Assert.Equal(Day("2026-11-21"), AppealDeadlines.Of(new AppealTerms(AppealKind.Statement, Today), Today, calendar).Day);
    }

    [Fact]
    public void An_urgent_request_is_answered_within_forty_eight_hours_whatever_the_days()
    {
        // Over a weekend with the change to winter time: the hours are real ones.
        var received = AppealDeadlines.MomentOf(Day("2026-10-24"), new TimeOnly(10, 0));
        var terms = new AppealTerms(AppealKind.InformationRequest, Day("2026-10-24"), received, IsUrgent: true);
        var deadline = AppealDeadlines.Of(terms, Day("2026-10-26"), new WorkCalendar([Day("2026-10-26")]));

        Assert.Equal(new DateTimeOffset(2026, 10, 24, 7, 0, 0, TimeSpan.Zero), received);
        Assert.Equal(received.AddHours(48), deadline.At);
        Assert.Equal(Day("2026-10-26"), deadline.Day);
    }

    [Fact]
    public void A_time_the_clock_skips_or_repeats_still_names_one_moment()
    {
        Assert.Equal(new DateTimeOffset(2027, 3, 28, 1, 30, 0, TimeSpan.Zero), AppealDeadlines.MomentOf(Day("2027-03-28"), new TimeOnly(3, 30)));

        // The earlier of the two, so the deadline is never later than it should be.
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), AppealDeadlines.MomentOf(Day("2026-10-25"), new TimeOnly(3, 30)));
    }

    [Fact]
    public void The_longest_deadline_is_forty_five_days_of_an_appeal_and_twenty_working_days_of_a_request()
    {
        Assert.Equal(Day("2026-12-05"), AppealDeadlines.LongestOf(AppealKind.Statement, Day("2026-10-19"), Today, Plain));
        Assert.Equal(Day("2026-11-18"), AppealDeadlines.LongestOf(AppealKind.InformationRequest, Today, Day("2026-10-23"), Plain));
        Assert.Equal(Day("2026-11-19"), AppealDeadlines.LongestOf(AppealKind.InformationRequest, Today, Today, new WorkCalendar([Day("2026-11-16")])));
    }

    [Fact]
    public void An_appeal_is_sent_on_within_five_days_of_its_receipt()
    {
        var calendar = new WorkCalendar([Day("2026-10-26")]);

        Assert.Equal(Day("2026-10-26"), AppealDeadlines.RedirectBy(AppealKind.Statement, Today, calendar));
        Assert.Equal(Day("2026-10-29"), AppealDeadlines.RedirectBy(AppealKind.InformationRequest, Today, calendar));
    }

    [Fact]
    public void Terms_that_contradict_each_other_are_refused()
    {
        AppealTerms[] wrong =
        [
            new(AppealKind.Statement, Today.AddDays(1)),
            new(AppealKind.Statement, Today.AddDays(-AppealTerms.MaxDaysBefore - 1)),
            new(AppealKind.InformationRequest, Today, IsSimple: true),
            new(AppealKind.Complaint, Today, DateTimeOffset.UnixEpoch, IsUrgent: true),
            new(AppealKind.InformationRequest, Today, IsUrgent: true),
        ];

        Assert.All(wrong, static terms => Assert.Throws<DomainException>(() => terms.Check(Today)));
        new AppealTerms(AppealKind.Statement, Today.AddDays(-AppealTerms.MaxDaysBefore)).Check(Today);
    }

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="day">The day (<c>2026-10-21</c>).</param>
    /// <returns>Its value.</returns>
    private static DateOnly Day(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
