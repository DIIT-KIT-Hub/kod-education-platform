using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Resolutions;

/// <summary>
/// The rules of one resolution: its people, its days, its reports and its end.
/// </summary>
public sealed class ResolutionTests
{
    /// <summary>
    /// The author of the resolutions.
    /// </summary>
    private static readonly Guid Author = Guid.NewGuid();

    /// <summary>
    /// The responsible person.
    /// </summary>
    private static readonly Guid Leader = Guid.NewGuid();

    /// <summary>
    /// The person who helps.
    /// </summary>
    private static readonly Guid Helper = Guid.NewGuid();

    /// <summary>
    /// The current moment (13:00 in Kyiv).
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 21, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Today in Kyiv time.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public void Exactly_one_person_is_responsible_and_nobody_is_there_twice()
    {
        Assert.Throws<DomainException>(() => Write(null, new ResolutionPerson(Helper, ResolutionPart.CoExecutor)));
        Assert.Throws<DomainException>(() => Write(null, Lead(), new ResolutionPerson(Helper, ResolutionPart.Responsible)));
        Assert.Throws<DomainException>(() => Write(null, Lead(), new ResolutionPerson(Leader, ResolutionPart.CoExecutor)));
        Assert.Throws<DomainException>(() => Write(null, new ResolutionPerson(Author, ResolutionPart.Responsible)));
        var crowd = Enumerable.Range(0, Resolution.MaxAssignees).Select(static _ => new ResolutionPerson(Guid.NewGuid(), ResolutionPart.ForInformation));
        Assert.Throws<DomainException>(() => Write(null, [Lead(), .. crowd]));

        Assert.Equal(Leader, Write(null, Lead(), Help()).Responsible.UserId);
    }

    [Fact]
    public void The_last_day_is_neither_over_nor_further_than_a_year()
    {
        Assert.Throws<DomainException>(() => Write(Today.AddDays(-1), Lead()));
        Assert.Throws<DomainException>(() => Write(Today.AddDays(366), Lead()));
        Assert.Equal(Today, Write(Today, Lead()).DueOn);
        Assert.Null(Write(null, Lead()).DueOn);
    }

    [Fact]
    public void A_part_handed_on_ends_no_later_than_the_resolution_above_it()
    {
        var above = Write(Today.AddDays(5), Lead());

        Assert.Throws<DomainException>(() => HandOn(above, Today.AddDays(6)));
        var below = HandOn(above, null);

        Assert.Equal(((Guid?)above.Id, 2, above.DueOn), (below.ParentId, below.Depth, below.DueOn));
        Assert.Throws<DomainException>(() => above.MoveDue(Today.AddDays(3), "Раніше", Author, Now, null, below.DueOn));
        Assert.Throws<DomainException>(() => below.MoveDue(Today.AddDays(7), "Пізніше", Leader, Now, above, null));
    }

    [Fact]
    public void Resolutions_are_handed_on_only_so_deep()
    {
        var current = Write(null, Lead());
        for (var depth = 2; depth <= Resolution.MaxDepth; depth++)
        {
            current = HandOn(current, null);
            Assert.Equal(depth, current.Depth);
        }

        Assert.Throws<DomainException>(() => HandOn(current, null));
    }

    [Fact]
    public void The_accepted_report_of_the_responsible_person_ends_the_resolution()
    {
        var resolution = Write(Today, Lead(), Help());
        var helper = resolution.Assignees.Single(static a => a.UserId == Helper);
        resolution.Report(helper, "Дані зібрано", [], Helper, Now);
        resolution.Accept(helper, Author, Now);
        Assert.Equal(ResolutionState.Active, resolution.State);
        Assert.Null(resolution.ExecutedOn);

        resolution.Report(resolution.Responsible, "Готово", [], Leader, Now);
        Assert.Equal(Today, resolution.ExecutedOn);
        resolution.Return(resolution.Responsible, "Додайте копію", Author, Now);
        Assert.Null(resolution.ExecutedOn);
        Assert.True(resolution.Responsible.IsAwaited);

        // The day of the report counts, not the day it was accepted.
        resolution.Report(resolution.Responsible, "Копію додано", [], Leader, Now.AddDays(1));
        Assert.Null(resolution.Responsible.ReturnReason);
        resolution.Accept(resolution.Responsible, Author, Now.AddDays(3));
        Assert.Equal((ResolutionState.Done, (DateOnly?)Today.AddDays(1)), (resolution.State, resolution.ExecutedOn));

        Assert.Throws<DomainException>(() => resolution.Cancel(null, Author, Now));
        Assert.Throws<DomainException>(() => resolution.SetControl(true, null, Author, Now));
        Assert.Throws<DomainException>(() => HandOn(resolution, null));
    }

    [Fact]
    public void Only_a_report_that_is_there_is_judged_and_only_one_that_is_asked_is_given()
    {
        var resolution = Write(null, Lead(), new ResolutionPerson(Helper, ResolutionPart.ForInformation));
        var told = resolution.Assignees.Single(static a => a.UserId == Helper);

        Assert.Throws<DomainException>(() => resolution.Report(told, "Знаю", [], Helper, Now));
        Assert.Throws<DomainException>(() => resolution.Accept(resolution.Responsible, Author, Now));
        Assert.Throws<DomainException>(() => resolution.Return(resolution.Responsible, "Причина", Author, Now));
        resolution.Report(resolution.Responsible, "Готово", [], Leader, Now);
        Assert.Throws<DomainException>(() => resolution.Report(resolution.Responsible, "Ще раз", [], Leader, Now));
    }

    [Fact]
    public void People_change_while_they_have_not_reported()
    {
        var resolution = Write(Today, Lead(), Help());
        var newcomer = Guid.NewGuid();

        var removed = resolution.SetPeople([Lead(), new ResolutionPerson(newcomer, ResolutionPart.CoExecutor)], Author, Now, hasOpenBelow: true);

        Assert.Equal([Helper], removed);
        Assert.Equal(Today, resolution.Assignees.Single(a => a.UserId == newcomer).DueOn);
        var other = new ResolutionPerson(newcomer, ResolutionPart.Responsible);
        Assert.Throws<DomainException>(() => resolution.SetPeople([other], Author, Now, hasOpenBelow: true));

        resolution.Report(resolution.Responsible, "Готово", [], Leader, Now);
        Assert.Throws<DomainException>(() => resolution.SetPeople([other], Author, Now, hasOpenBelow: false));
    }

    [Fact]
    public void Every_change_counts_and_a_change_of_nothing_does_not()
    {
        var resolution = Write(Today, Lead());
        var before = resolution.Revision;

        Assert.Null(resolution.SetControl(false, null, Author, Now));
        Assert.Equal(before, resolution.Revision);
        Assert.NotNull(resolution.SetControl(true, null, Author, Now));
        resolution.MoveDue(Today.AddDays(1), "Чекаємо на лист", Author, Now, null, null);
        Assert.Equal(before + 2, resolution.Revision);
        Assert.Throws<DomainException>(() => resolution.MoveDue(Today.AddDays(1), "Той самий день", Author, Now, null, null));
        Assert.All(resolution.Assignees, a => Assert.Equal(resolution.DueOn, a.DueOn));
    }

    [Fact]
    public void Taking_off_control_needs_a_reason_and_taking_under_it_none()
    {
        var resolution = Write(Today, Lead());

        Assert.Null(resolution.SetControl(true, null, Author, Now)!.Reason);
        Assert.Throws<DomainException>(() => resolution.SetControl(false, null, Author, Now));
        Assert.True(resolution.IsControlled);
        var change = resolution.SetControl(false, "Питання вирішено", Author, Now);
        Assert.Equal((false, "Питання вирішено", Author), (change!.IsControlled, change.Reason, change.UserId));
    }

    [Fact]
    public void A_resolution_that_needs_a_signature_is_a_draft_until_it_is_signed()
    {
        var resolution = Draft(Today.AddDays(2));
        Assert.Equal((ResolutionState.Draft, false), (resolution.State, resolution.IsIssued));
        Assert.Empty(resolution.TakeDomainEvents());
        Assert.Throws<DomainException>(() => resolution.Report(resolution.Responsible, "Готово", [], Leader, Now));

        var signature = resolution.Sign(Evidence(), Now, null);

        Assert.Equal((ResolutionState.Active, true, false), (resolution.State, resolution.IsIssued, resolution.IsChangedAfterSigning));
        Assert.Equal((resolution.Wording, "serial-1"), (signature.Wording, signature.CertificateSerialNumber));
        Assert.Single(resolution.TakeDomainEvents());
        Assert.Throws<DomainException>(() => resolution.Sign(Evidence(), Now, null));
    }

    [Fact]
    public void A_draft_whose_day_has_passed_is_not_signed_until_the_day_is_moved()
    {
        var resolution = Draft(Today);

        Assert.Throws<DomainException>(() => resolution.Sign(Evidence(), Now.AddDays(2), null));
        resolution.MoveDue(Today.AddDays(5), "Підпис затримався", Author, Now.AddDays(2), null, null);
        resolution.Sign(Evidence(), Now.AddDays(2), null);
        Assert.Equal(ResolutionState.Active, resolution.State);
    }

    [Fact]
    public void Another_day_or_other_people_change_what_was_signed_and_control_does_not()
    {
        var resolution = Write(Today, Lead(), Help());
        resolution.Sign(Evidence(), Now, null);

        resolution.SetControl(true, null, Author, Now);
        Assert.False(resolution.IsChangedAfterSigning);
        resolution.MoveDue(Today.AddDays(1), "Чекаємо на лист", Author, Now, null, null);
        Assert.True(resolution.IsChangedAfterSigning);
        resolution.Sign(Evidence(), Now, null);
        Assert.False(resolution.IsChangedAfterSigning);
        resolution.SetPeople([Lead()], Author, Now, hasOpenBelow: false);
        Assert.True(resolution.IsChangedAfterSigning);
    }

    [Fact]
    public void Working_days_pass_over_the_weekend_and_the_days_nobody_works()
    {
        // Today is a Wednesday; the last day is the Tuesday after, and nobody works on the Friday between.
        var resolution = Write(Today.AddDays(6), Lead());
        var calendar = new WorkCalendar([Today.AddDays(2)]);

        Assert.Equal(3, ResolutionDays.Of(resolution, Today, calendar));
        Assert.Equal(4, ResolutionDays.Of(resolution, Today, new WorkCalendar([])));
        Assert.Equal(0, ResolutionDays.Of(resolution, Today.AddDays(6), calendar));
        Assert.Equal(2, ResolutionDays.Of(resolution, Today.AddDays(8), calendar));
        Assert.Null(ResolutionDays.Of(Write(null, Lead()), Today, calendar));

        resolution.MoveDue(Today.AddDays(7), "Чекаємо на лист", Author, Now, null, null);
        Assert.Equal(4, ResolutionDays.Of(resolution, Today, calendar));
    }

    [Fact]
    public void What_was_executed_late_tells_by_how_many_working_days_and_what_was_in_time_tells_nothing()
    {
        // The last day is the Friday; the report came on the Monday after it.
        var late = Write(Today.AddDays(2), Lead());
        late.Report(late.Responsible, "Готово", [], Leader, Now.AddDays(5));
        late.Accept(late.Responsible, Author, Now.AddDays(9));
        Assert.Equal(1, ResolutionDays.Of(late, Today.AddDays(20), new WorkCalendar([])));

        var intime = Write(Today.AddDays(2), Lead());
        intime.Report(intime.Responsible, "Готово", [], Leader, Now);
        intime.Accept(intime.Responsible, Author, Now);
        Assert.Null(ResolutionDays.Of(intime, Today.AddDays(20), new WorkCalendar([])));
    }

    private static SignedResolutionStatement Evidence() => new([1], [2], "КНЕДП «Тест»", "serial-1");

    private static Resolution Draft(DateOnly? dueOn) => new(Guid.NewGuid(), null, Author, "Підготувати відповідь", dueOn, false, [Lead()], Now, requiresSignature: true);

    private static ResolutionPerson Lead() => new(Leader, ResolutionPart.Responsible);

    private static ResolutionPerson Help() => new(Helper, ResolutionPart.CoExecutor);

    private static Resolution Write(DateOnly? dueOn, params ResolutionPerson[] people) => new(Guid.NewGuid(), null, Author, "Підготувати відповідь", dueOn, false, people, Now);

    private static Resolution HandOn(Resolution above, DateOnly? dueOn)
        => new(above.DocumentId, above, Leader, "Зібрати дані", dueOn, false, [new ResolutionPerson(Guid.NewGuid(), ResolutionPart.Responsible)], Now);
}
