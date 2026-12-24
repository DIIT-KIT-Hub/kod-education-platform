using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The deadlines of the stages of a route: when they begin, when they end and how the current one is moved.
/// </summary>
public sealed class DeadlineTests
{
    /// <summary>Wednesday, 13:00 in Kyiv (summer time; the clocks go back on the 25th).</summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Author = Guid.CreateVersion7();
    private static readonly Guid First = Guid.CreateVersion7();
    private static readonly Guid Second = Guid.CreateVersion7();
    private static readonly Guid Third = Guid.CreateVersion7();

    [Fact]
    public void A_deadline_is_the_end_of_a_kyiv_day()
    {
        Assert.Equal(new DateTimeOffset(2026, 10, 24, 20, 59, 59, TimeSpan.Zero), DeadlineRules.After(Now, 3));

        // The 26th is a day of winter time.
        Assert.Equal(new DateTimeOffset(2026, 10, 26, 21, 59, 59, TimeSpan.Zero), DeadlineRules.After(Now, 5));

        // Half past midnight of the 22nd in Kyiv is still the 21st in UTC.
        Assert.Equal(DeadlineRules.EndOf(new DateOnly(2026, 10, 23)), DeadlineRules.After(new DateTimeOffset(2026, 10, 21, 21, 30, 0, TimeSpan.Zero), 1));
    }

    [Fact]
    public void Each_stage_has_its_days_from_the_moment_it_opens()
    {
        var document = Create(Stage(3, First), Stage(5, Second), Stage(null, Third));
        Assert.All(document.Signers, static s => Assert.Null(s.DueAt));

        document.Submit(Now);
        Assert.Equal((Now, DeadlineRules.After(Now, 3)), (Of(document, First).WaitingSince, Of(document, First).DueAt));
        Assert.Equal((null, null), (Of(document, Second).WaitingSince, Of(document, Second).DueAt));
        Assert.Equal(DeadlineRules.After(Now, 3), document.CurrentDueAt);

        var later = Now.AddDays(2);
        document.Approve(First, null, later);
        Assert.Equal((later, DeadlineRules.After(later, 5)), (Of(document, Second).WaitingSince, Of(document, Second).DueAt));
        Assert.Null(Of(document, Third).DueAt);

        document.Approve(Second, null, later);
        Assert.Equal((later, null), (Of(document, Third).WaitingSince, Of(document, Third).DueAt));
        Assert.Null(document.CurrentDueAt);
    }

    [Fact]
    public void A_document_sent_again_has_its_days_anew()
    {
        var document = Create(Stage(3, First));
        document.Submit(Now);
        document.DeclineApproval(First, "Виправити", Now.AddDays(1));

        document.Submit(Now.AddDays(10));

        Assert.Equal(DeadlineRules.After(Now.AddDays(10), 3), document.CurrentDueAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(366)]
    public void A_stage_has_between_a_day_and_a_year(int days)
        => Assert.Throws<DomainException>(() => Create(Stage(days, First)));

    [Fact]
    public void A_moved_deadline_is_everybodys_on_the_stage_and_nobody_elses()
    {
        var document = Create(Stage(3, First, Second), Stage(5, Third));
        document.Submit(Now);
        document.Approve(First, null, Now);
        var before = Of(document, First).DueAt;
        var day = new DateOnly(2026, 11, 2);

        var change = document.MoveDeadline(day, "Керівник у відпустці", Author, Now.AddHours(1));

        Assert.Equal(DeadlineRules.EndOf(day), Of(document, Second).DueAt);
        Assert.Equal(before, Of(document, First).DueAt);
        Assert.Null(Of(document, Third).DueAt);
        Assert.Equal((DeadlineRules.After(Now, 3), DeadlineRules.EndOf(day), "Керівник у відпустці", Author), (change.PreviousDueAt, change.DueAt, change.Reason, change.UserId));

        // The next stage still has the days of its own.
        document.Approve(Second, null, Now.AddDays(1));
        Assert.Equal(DeadlineRules.After(Now.AddDays(1), 5), document.CurrentDueAt);
    }

    [Fact]
    public void A_stage_without_a_deadline_may_be_given_one()
    {
        var document = Create(Stage(null, First));
        document.Submit(Now);

        var change = document.MoveDeadline(new DateOnly(2026, 10, 21), "Терміново", Author, Now);

        Assert.Null(change.PreviousDueAt);
        Assert.Equal(DeadlineRules.EndOf(new DateOnly(2026, 10, 21)), document.CurrentDueAt);
    }

    [Fact]
    public void A_deadline_moves_only_forward_of_today_within_a_year_with_a_reason_and_while_somebody_is_awaited()
    {
        var document = Create(Stage(3, First));
        var day = new DateOnly(2026, 10, 30);
        Assert.Throws<DomainException>(() => document.MoveDeadline(day, "Причина", Author, Now));

        document.Submit(Now);
        Assert.Throws<DomainException>(() => document.MoveDeadline(new DateOnly(2026, 10, 20), "Причина", Author, Now));
        Assert.Throws<DomainException>(() => document.MoveDeadline(new DateOnly(2027, 10, 22), "Причина", Author, Now));
        Assert.Throws<DomainException>(() => document.MoveDeadline(new DateOnly(2026, 10, 24), "Причина", Author, Now));
        Assert.Throws<DomainException>(() => document.MoveDeadline(day, "  ", Author, Now));
        Assert.Equal(DeadlineRules.After(Now, 3), document.CurrentDueAt);

        document.Approve(First, null, Now);
        Assert.Throws<DomainException>(() => document.MoveDeadline(day, "Причина", Author, Now));
    }

    private static DocumentSigner Of(Document document, Guid person) => document.Signers.Single(s => s.UserId == person);

    private static RouteStage Stage(int? days, params Guid[] people)
        => RouteOf.Stage([.. people.Select(static id => (id, ParticipantRole.Approve))]) with { DaysLimit = days };

    private static Document Create(params RouteStage[] stages)
    {
        var file = new StoredFile("order.pdf", "application/pdf", 1024, new string('a', 64), "documents/2026/10/" + new string('0', 32));
        var document = new Document("2026/000001", "Наказ", null, BuiltInDocumentTypes.Order, Author, Guid.CreateVersion7(), file);
        document.SetRoute(stages, Now);
        return document;
    }
}
