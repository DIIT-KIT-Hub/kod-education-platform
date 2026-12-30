using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The terms of a contract by themselves: what they may say, the state on a day, the prolongation and the closing.
/// </summary>
public sealed class ContractTermsTests
{
    /// <summary>
    /// The day of the tests.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    /// <summary>
    /// The moment of the tests.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The terms the tests start from: the year 2026.
    /// </summary>
    private static readonly ContractTermValues Year = new(
        "12-К", new DateOnly(2025, 12, 20), "Постачання паперу", 1000.50m, "UAH", true, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), ContractProlongation.None, null, null, null, null, null);

    [Theory]
    [InlineData("2027-03-01", ContractState.Active)]
    [InlineData("2026-12-21", ContractState.Active)]
    [InlineData("2026-12-20", ContractState.Expiring)]
    [InlineData("2026-10-21", ContractState.Expiring)]
    [InlineData("2026-10-20", ContractState.Expired)]
    [InlineData(null, ContractState.Active)]
    public void The_state_follows_the_last_day(string? end, ContractState expected)
    {
        var terms = Terms(Year with { EndsOn = DayOf(end) });

        Assert.Equal(expected, ContractStates.Of(terms, DocumentStatus.Signed, Today, 60));
        Assert.Equal(expected, ContractStates.Of(terms, DocumentStatus.Approved, Today, 60));
        Assert.Equal(ContractState.Draft, ContractStates.Of(terms, DocumentStatus.InSigning, Today, 60));
        Assert.Equal(ContractState.Draft, ContractStates.Of(terms, DocumentStatus.Rejected, Today, 60));
        Assert.Equal(ContractState.Annulled, ContractStates.Of(terms, DocumentStatus.Annulled, Today, 60));
    }

    [Theory]
    [InlineData("2026-11-30", ContractState.Expiring)]
    [InlineData("2026-11-20", ContractState.Expiring)]
    [InlineData("2026-11-19", ContractState.Active)]
    [InlineData("2027-03-01", ContractState.Active)]
    public void A_contract_that_prolongs_itself_is_judged_by_the_last_day_to_refuse(string end, ContractState expected)
    {
        var terms = Terms(Prolonged(end, 12, 30));

        Assert.Equal(DayOf(end)!.Value.AddDays(-30), terms.NoticeOn);
        Assert.Equal(expected, ContractStates.Of(terms, DocumentStatus.Signed, Today, 60));
    }

    [Theory]
    [InlineData("2026-10-20", 12, "2027-10-20")]
    [InlineData("2026-06-15", 1, "2026-11-15")]
    [InlineData("2026-08-31", 1, "2026-10-31")]
    [InlineData("2026-09-30", 1, "2026-10-31")]
    public void An_ended_term_goes_on_for_whole_periods(string end, int months, string expected)
    {
        var terms = Terms(Prolonged(end, months, 30));

        var change = Assert.Single(terms.RollOver(Today, Now.AddHours(1)));

        Assert.Equal(DayOf(expected), terms.EndsOn);
        Assert.Equal(DayOf(expected)!.Value.AddDays(-30), terms.NoticeOn);
        Assert.Equal((ContractField.EndsOn, end, expected), (change.Field, change.Before, change.After));
        Assert.Null(change.UserId);
    }

    [Fact]
    public void The_last_day_belongs_to_the_term()
        => Assert.Empty(Terms(Prolonged("2026-10-21", 12, 30)).RollOver(Today, Now));

    [Fact]
    public void A_closed_contract_neither_goes_on_nor_changes()
    {
        var terms = Terms(Prolonged("2026-10-20", 12, 30));
        terms.Close(ContractClosure.Terminated, Today, "Порушення строків", Guid.NewGuid(), Today, Now);

        Assert.Equal(ContractState.Terminated, ContractStates.Of(terms, DocumentStatus.Signed, Today, 60));
        Assert.Empty(terms.RollOver(Today, Now));
        Assert.Throws<DomainException>(() => terms.Change(Year, Now, null, null));
        Assert.Throws<DomainException>(() => terms.Close(ContractClosure.Completed, Today, null, Guid.NewGuid(), Today, Now));
    }

    [Fact]
    public void A_contract_is_closed_by_a_day_of_its_term_and_terminated_with_a_reason()
    {
        var terms = Terms(Year);

        Assert.Throws<DomainException>(() => terms.Close(ContractClosure.Terminated, Today, " ", Guid.NewGuid(), Today, Now));
        Assert.Throws<DomainException>(() => terms.Close(ContractClosure.Completed, Today.AddDays(1), null, Guid.NewGuid(), Today, Now));
        Assert.Throws<DomainException>(() => terms.Close(ContractClosure.Completed, new DateOnly(2025, 12, 31), null, Guid.NewGuid(), Today, Now));
        Assert.Null(terms.Closure);

        terms.Close(ContractClosure.Completed, Today, null, Guid.NewGuid(), Today, Now);
        Assert.Equal(ContractState.Completed, ContractStates.Of(terms, DocumentStatus.Signed, Today, 60));
    }

    [Fact]
    public void Terms_that_make_no_sense_are_refused()
    {
        ContractTermValues[] wrong =
        [
            Year with { Subject = " " },
            Year with { EndsOn = new DateOnly(2025, 12, 31) },
            Year with { Amount = -0.01m },
            Year with { Amount = 1.001m },
            Year with { Currency = "ГРН" },
            Year with { Currency = null },
            Prolonged("2026-12-31", 0, 30),
            Prolonged("2026-12-31", 12, 0),
            Prolonged("2026-12-31", 12, 30) with { EndsOn = null },
        ];

        Assert.All(wrong, static values => Assert.Throws<DomainException>(() => Terms(values)));
        Assert.Equal(0m, Terms(Year with { Amount = 0m }).Amount);
        Assert.Null(Terms(Year with { Amount = null }).Currency);
    }

    [Fact]
    public void A_change_tells_each_term_that_changed_and_never_what_the_notes_say()
    {
        var terms = Terms(Year);
        _ = terms.TakeDomainEvents();

        Assert.Empty(terms.Change(Year, Now.AddHours(1), null, null));
        Assert.Equal(Now, terms.ChangedAt);
        Assert.Empty(terms.TakeDomainEvents());

        var changes = terms.Change(Year with { Amount = 2000m, Notes = "Таємна нотатка" }, Now.AddHours(1), Guid.NewGuid(), null);
        Assert.Equal([ContractField.Amount, ContractField.Notes], changes.Select(static c => c.Field));
        Assert.Equal(("1000.50", "2000.00"), (changes[0].Before, changes[0].After));
        Assert.Null(changes[1].Before);
        Assert.Null(changes[1].After);
        Assert.IsType<ContractTermsChanged>(Assert.Single(terms.TakeDomainEvents()));
    }

    [Fact]
    public void A_reminder_tells_what_it_is_about()
    {
        var terms = Terms(Year);
        _ = terms.TakeDomainEvents();

        var notice = terms.Remind(ContractNoticeKind.Expired, Today, 0);

        Assert.Equal((terms.Id, ContractNoticeKind.Expired, Today, 0), (notice.ContractId, notice.Kind, notice.Day, notice.Days));
        Assert.Equal(ContractReminder.Expired, Assert.IsType<ContractReminderDue>(Assert.Single(terms.TakeDomainEvents())).Reminder);
    }

    [Fact]
    public void The_days_of_the_reminders_are_sorted_and_checked()
    {
        var options = new ContractOptions();
        Assert.Equal([7, 30, 60], options.GetReminders());
        Assert.Equal(60, options.SoonDays);

        options.RemindDays.Add(14);
        options.RemindDays.Add(3);
        Assert.Equal([3, 14], options.GetReminders());
        Assert.Empty(options.Validate(new(options)));
        options.RemindDays.Add(0);
        Assert.Single(options.Validate(new(options)));
    }

    /// <summary>
    /// The card of a contract.
    /// </summary>
    /// <param name="values">What it says.</param>
    /// <returns>The card.</returns>
    private static ContractTerms Terms(ContractTermValues values) => new(Guid.NewGuid(), values, Now);

    /// <summary>
    /// Terms that prolong themselves.
    /// </summary>
    /// <param name="end">The last day.</param>
    /// <param name="months">The period.</param>
    /// <param name="notice">The notice in days.</param>
    /// <returns>The terms.</returns>
    private static ContractTermValues Prolonged(string end, int months, int notice)
        => Year with { EndsOn = DayOf(end), Prolongation = ContractProlongation.Automatic, ProlongationMonths = months, NoticeDays = notice };

    /// <summary>
    /// Reads a day.
    /// </summary>
    /// <param name="day">The day as <c>yyyy-MM-dd</c>.</param>
    /// <returns>The day read, or <see langword="null"/>.</returns>
    private static DateOnly? DayOf(string? day) => day is null ? null : DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
