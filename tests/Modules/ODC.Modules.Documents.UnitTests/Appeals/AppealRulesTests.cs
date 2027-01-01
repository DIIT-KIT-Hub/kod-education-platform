using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// What an appeal itself allows and refuses: its terms, extensions, returns, forwarding, answers and the erasure of the applicant.
/// </summary>
public sealed class AppealRulesTests
{
    /// <summary>
    /// The day the appeals come in, a Monday.
    /// </summary>
    private static readonly DateOnly Received = new(2026, 10, 5);

    /// <summary>
    /// Noon in Kyiv two days later.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 10, 7, 9, 0, 0, TimeSpan.Zero);

    private static readonly WorkCalendar Calendar = new([]);
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Unit = Guid.NewGuid();

    [Fact]
    public void Terms_name_what_the_deadline_is_counted_from()
    {
        Refuses("дату надходження", () => new AppealTerms(AppealKind.Statement, Received.AddDays(1)).Check(Received));
        Refuses("дату надходження", () => new AppealTerms(AppealKind.Statement, Received.AddDays(-367)).Check(Received));
        Refuses("не стосується запитів", () => new AppealTerms(AppealKind.InformationRequest, Received, IsSimple: true).Check(Received));
        Refuses("лише запит на інформацію", () => new AppealTerms(AppealKind.Statement, Received, IsUrgent: true).Check(Received));
        Refuses("вкажіть час надходження", () => new AppealTerms(AppealKind.InformationRequest, Received, IsUrgent: true).Check(Received));
        Refuses("ще не настав", () => Urgent(Now.AddMinutes(1)));
        Assert.Equal(new DateOnly(2026, 10, 20), Of(AppealKind.Statement, isSimple: true).DueOn);
    }

    [Fact]
    public void An_extension_stays_within_the_law_and_the_applicant_is_told_in_time()
    {
        var appeal = Of(AppealKind.Statement);
        var latest = Received.AddDays(AppealDeadlines.LongestDays);
        Refuses("Новий строк має бути", () => Extend(appeal, appeal.DueOn, Received));
        Refuses("Новий строк має бути", () => Extend(appeal, latest.AddDays(1), Received));
        Refuses("повідомили заявника", () => Extend(appeal, latest, Received.AddDays(-1)));
        Refuses("повідомили заявника", () => Extend(appeal, latest, Received.AddDays(3)));
        Refuses("можна було до", () => Extend(appeal, latest, appeal.DueOn.AddDays(1), moment: Now.AddDays(60)));
        Extend(appeal, latest, Received.AddDays(1));
        Assert.Equal((AppealState.Extended, latest), (appeal.State, appeal.DueOn));
        Refuses("уже найдовший", () => Extend(appeal, latest.AddDays(1), Received));

        var request = Of(AppealKind.InformationRequest);
        Refuses("Оберіть підставу", () => Extend(request, Received.AddDays(20), Received));
        Refuses("можна було до", () => Extend(request, Received.AddDays(20), Received.AddDays(8), RequestExtensionGround.LargeVolume, Now.AddDays(10)));
        Assert.Equal(request.DueOn, request.LastNoticeDay);
        Extend(request, Received.AddDays(20), Received, RequestExtensionGround.LargeVolume);
        Assert.False(request.IsExtendable);
        Refuses("лише один раз", () => Extend(request, Received.AddDays(22), Received, RequestExtensionGround.LargeVolume));

        var urgent = Urgent(Now.AddHours(-3));
        Assert.Equal((false, null), (urgent.IsExtendable, urgent.LastNoticeDay));
        Refuses("не продовжують", () => Extend(urgent, Received.AddDays(20), Received, RequestExtensionGround.LargeVolume));
    }

    [Fact]
    public void Only_a_running_deadline_of_an_appeal_is_shortened()
    {
        var appeal = Of(AppealKind.Proposal);
        Refuses("Новий строк має бути", () => appeal.Shorten(Received, "Терміново", Actor, Now));
        Refuses("Новий строк має бути", () => appeal.Shorten(appeal.DueOn, "Терміново", Actor, Now));
        Refuses("вже минув", () => appeal.Shorten(appeal.DueOn, "Терміново", Actor, Now.AddDays(60)));
        Refuses("Скоротити можна лише", () => Of(AppealKind.InformationRequest).Shorten(Received.AddDays(3), "Терміново", Actor, Now));

        appeal.Shorten(Received.AddDays(9), "Терміново", Actor, Now);
        Assert.Equal(Received.AddDays(9), appeal.DueOn);
        Assert.False(appeal.IsOverdue(Now));
        Assert.True(appeal.IsOverdue(Now.AddDays(9)));
    }

    [Fact]
    public void An_appeal_is_returned_with_an_explanation_and_a_request_never()
    {
        var appeal = Of(AppealKind.Complaint);
        appeal.PlanReturn(AppealReturnReason.MissingData, Actor, Now);
        var steps = appeal.Actions.Count;
        appeal.PlanReturn(AppealReturnReason.MissingData, Actor, Now);
        Assert.Equal((steps, Received.AddDays(5)), (appeal.Actions.Count, appeal.ReturnBy));
        appeal.PlanReturn(null, Actor, Now);
        Assert.Null(appeal.ReturnBy);

        Refuses("День повернення", () => appeal.Return(AppealReturnReason.Improper, Received.AddDays(-1), "Немає підпису", Actor, Now));
        Refuses("не повертають", () => Of(AppealKind.InformationRequest).PlanReturn(AppealReturnReason.Improper, Actor, Now));
        Assert.Null(appeal.IsInTime);
        appeal.Return(AppealReturnReason.Improper, Received.AddDays(1), "Немає підпису", Actor, Now);
        Assert.Equal((AppealState.Returned, true), (appeal.State, appeal.IsInTime));
        Refuses("уже завершено", () => appeal.Assign(Unit, Actor, isControlled: false, null, Actor, Now));

        appeal.Reopen("Виправили", Actor, Now);
        Assert.Equal((AppealState.Registered, null), (appeal.State, appeal.ReturnedOn));
    }

    [Fact]
    public void An_appeal_is_set_aside_only_for_a_reason_that_fits_it()
    {
        var decision = new AppealSettingAside(AppealSetAsideReason.Repeated, "Голова", Received, Received.AddDays(1), "Вже відповіли", Guid.NewGuid());
        var appeal = Of(AppealKind.Statement);

        Refuses("без розгляду", () => Of(AppealKind.InformationRequest).SetAside(decision, Actor, Now));
        Refuses("лише під час реєстрації", () => appeal.SetAside(decision with { Reason = AppealSetAsideReason.Anonymous }, Actor, Now));
        Refuses("лише скаргу", () => appeal.SetAside(decision with { Reason = AppealSetAsideReason.LateComplaint }, Actor, Now));
        Refuses("попереднє звернення", () => appeal.SetAside(decision with { PreviousAppealId = null }, Actor, Now));
        Refuses("День рішення", () => appeal.SetAside(decision with { DecidedOn = Received.AddDays(3) }, Actor, Now));
        Refuses("повідомили заявника", () => appeal.SetAside(decision with { InformedOn = Received.AddDays(3) }, Actor, Now));
        Refuses("у день рішення або пізніше", () => appeal.SetAside(decision with { DecidedOn = Received.AddDays(2) }, Actor, Now));

        appeal.SetAside(decision, Actor, Now);
        Assert.Equal((AppealState.NotConsidered, decision.PreviousAppealId), (appeal.State, appeal.PreviousAppealId));

        var complaint = Of(AppealKind.Complaint);
        complaint.SetAside(decision with { Reason = AppealSetAsideReason.LateComplaint, PreviousAppealId = null }, Actor, Now);
        Assert.Equal((AppealState.NotConsidered, null), (complaint.State, complaint.PreviousAppealId));
    }

    [Fact]
    public void The_hours_of_an_urgent_request_end_with_the_minute_it_was_sent_on()
    {
        var received = Now.AddHours(-3);
        var urgent = Urgent(received);
        var today = Received.AddDays(2);
        Refuses("вкажіть і час", () => Redirect(urgent, today, null));
        Refuses("Час має бути", () => Redirect(urgent, today, new TimeOnly(8, 59)));
        Refuses("Час має бути", () => Redirect(urgent, today, new TimeOnly(12, 1)));
        Redirect(urgent, today, new TimeOnly(11, 0));
        Assert.Equal((AppealState.Redirected, received.AddHours(2), received.AddHours(48)), (urgent.State, urgent.FulfilledAt, urgent.FinishBy));

        // An ordinary one may be told of late; the journal says so.
        var late = Of(AppealKind.Statement);
        Refuses("День пересилання", () => Redirect(late, Received.AddDays(-1), null));
        Redirect(late, Received.AddDays(7), null, Now.AddDays(10));
        Assert.False(late.IsInTime);
    }

    [Fact]
    public void An_answer_is_a_document_completed_after_the_appeal_came()
    {
        var appeal = Of(AppealKind.Statement);
        Assert.False(appeal.CompleteAnswer(Now, Now));
        Refuses("ще до того", () => appeal.LinkAnswer(Guid.NewGuid(), Now.AddDays(-5), Actor, Now));
        Refuses("ще до того", () => Urgent(Now.AddHours(-3)).LinkAnswer(Guid.NewGuid(), Now.AddHours(-4), Actor, Now));
        appeal.UnlinkAnswer(Actor, Now);

        appeal.LinkAnswer(Guid.NewGuid(), null, Actor, Now);
        Refuses("ще не підписано", () => appeal.Close(AppealOutcome.Explained, Received, "Телефоном", Actor, Now));
        appeal.UnlinkAnswer(Actor, Now);
        Assert.Null(appeal.AnswerDocumentId);

        appeal.LinkAnswer(Guid.NewGuid(), Now, Actor, Now);
        Assert.Equal((AppealState.Answered, true), (appeal.State, appeal.IsInTime));
        Assert.False(appeal.CompleteAnswer(Now, Now));
        appeal.Close(AppealOutcome.Satisfied, null, null, Actor, Now);
        Assert.Equal((AppealState.Closed, Received.AddDays(2)), (appeal.State, appeal.AnsweredOn));
    }

    [Fact]
    public void Without_a_document_the_day_and_the_way_of_the_answer_are_told()
    {
        var appeal = Of(AppealKind.Statement);
        appeal.Assign(Unit, Actor, isControlled: true, null, Actor, Now);
        Assert.Equal(AppealState.InWork, appeal.State);
        Refuses("Повернути заявнику", () => appeal.Close(AppealOutcome.Returned, Received, "Поштою", Actor, Now));
        Refuses("вкажіть день відповіді", () => appeal.Close(AppealOutcome.Explained, null, "Телефоном", Actor, Now));
        Refuses("вкажіть день відповіді", () => appeal.Close(AppealOutcome.Explained, Received, " ", Actor, Now));
        Refuses("День відповіді", () => appeal.Close(AppealOutcome.Explained, Received.AddDays(3), "Телефоном", Actor, Now));
        Refuses("лише завершене", () => appeal.Reopen("Помилка", Actor, Now));
        Refuses("після закриття", () => appeal.Erase(Actor, Now));

        appeal.Close(AppealOutcome.Explained, Received, "Телефоном", Actor, Now);
        appeal.Reopen("Помилка", Actor, Now);
        Assert.Equal(AppealState.InWork, appeal.State);
    }

    [Fact]
    public void An_erased_appeal_keeps_its_subject_and_takes_nothing_new()
    {
        var anonymous = new Appeal(Facts(new AppealTerms(AppealKind.Statement, Received)) with { IsAnonymous = true }, Stamp(), AppealDeadlines.EndOf(Received), Unit, Actor, Now);
        Assert.Equal((AppealState.NotConsidered, null), (anonymous.State, anonymous.ApplicantName));
        Refuses("крім анонімного", () => anonymous.Reopen("Помилка", Actor, Now));

        var appeal = Of(AppealKind.Statement);
        var document = Guid.NewGuid();
        appeal.LinkFile(document, Actor, Now);
        appeal.LinkFile(document, Actor, Now);
        Assert.Single(appeal.Files);
        appeal.UnlinkFile(Guid.NewGuid(), Actor, Now);
        appeal.UnlinkFile(document, Actor, Now);
        Assert.Empty(appeal.Files);
        for (var n = 0; n < Appeal.MaxFiles; n++)
        {
            appeal.LinkFile(Guid.NewGuid(), Actor, Now);
        }

        Refuses("не більше", () => appeal.LinkFile(document, Actor, Now));

        appeal.Close(AppealOutcome.Explained, Received, "Телефоном", Actor, Now);
        appeal.Erase(Actor, Now);
        appeal.Erase(Actor, Now.AddDays(1));
        Assert.Equal((Now, null, null), (appeal.ErasedAt, appeal.ApplicantName, appeal.Summary));
        Assert.All(appeal.Actions, static action => Assert.Null(action.Note));
        Assert.Equal("Ремонт дороги", appeal.Subject);
        Refuses("додати документ не можна", () => appeal.LinkFile(document, Actor, Now));
        Refuses("не можна", () => appeal.Reopen("Помилка", Actor, Now));
    }

    [Fact]
    public void A_forwarded_appeal_names_who_sent_it_on()
    {
        var facts = Facts(new AppealTerms(AppealKind.Statement, Received)) with { Way = AppealWay.Forwarded };
        Assert.Throws<DomainException>(() => new Appeal(facts, Stamp(), AppealDeadlines.EndOf(Received), Unit, Actor, Now));

        var appeal = new Appeal(facts with { ForwardedBy = "Обласна рада", ForwardedNumber = "12/3" }, Stamp(), AppealDeadlines.EndOf(Received), Unit, Actor, Now);
        Assert.Equal(("Обласна рада", "12/3"), (appeal.ForwardedBy, appeal.ForwardedNumber));
    }

    /// <summary>
    /// An appeal of a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="isSimple">Whether it needs no study.</param>
    /// <returns>The appeal.</returns>
    private static Appeal Of(AppealKind kind, bool isSimple = false)
    {
        var terms = new AppealTerms(kind, Received, IsSimple: isSimple);
        return new Appeal(Facts(terms), Stamp(), AppealDeadlines.Of(terms, Calendar), Unit, Actor, Now);
    }

    /// <summary>
    /// A request to be answered within 48 hours.
    /// </summary>
    /// <param name="received">When it came.</param>
    /// <returns>The request.</returns>
    private static Appeal Urgent(DateTimeOffset received)
    {
        var terms = new AppealTerms(AppealKind.InformationRequest, Received.AddDays(2), received, IsUrgent: true);
        return new Appeal(Facts(terms), Stamp(), AppealDeadlines.Of(terms, Calendar), Unit, Actor, Now);
    }

    /// <summary>
    /// What is registered.
    /// </summary>
    /// <param name="terms">The terms.</param>
    /// <returns>The facts.</returns>
    private static AppealFacts Facts(AppealTerms terms)
        => new(terms, AppealWay.Post, null, null, false, false, false, new AppealApplicant("Бондар Олена"), "Ремонт дороги", "Яма біля школи", null);

    /// <summary>
    /// What the journal gives.
    /// </summary>
    /// <returns>The index and the day.</returns>
    private static RegistrationStamp Stamp() => new(Guid.NewGuid(), DocumentFlow.Incoming, 2026, 1, "Б-1", Received.AddDays(2));

    /// <summary>
    /// Extends an appeal.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <param name="day">The new day.</param>
    /// <param name="informed">When the applicant was told.</param>
    /// <param name="ground">The ground of a request.</param>
    /// <param name="moment">The moment, when another one.</param>
    private static void Extend(Appeal appeal, DateOnly day, DateOnly informed, RequestExtensionGround? ground = null, DateTimeOffset? moment = null)
        => appeal.Extend(new AppealExtension(day, "Потрібна перевірка", informed, ground, "Голова"), Calendar, Actor, moment ?? Now);

    /// <summary>
    /// Sends an appeal on to another body.
    /// </summary>
    /// <param name="appeal">The appeal.</param>
    /// <param name="day">The day.</param>
    /// <param name="time">The time of an urgent one.</param>
    /// <param name="moment">The moment, when another one.</param>
    private static void Redirect(Appeal appeal, DateOnly day, TimeOnly? time, DateTimeOffset? moment = null)
        => appeal.Redirect("Обласна рада", day, day, "Не наші повноваження", Calendar, Actor, moment ?? Now, time);

    /// <summary>
    /// Asserts that a step is refused.
    /// </summary>
    /// <param name="words">What the refusal says.</param>
    /// <param name="step">The step.</param>
    private static void Refuses(string words, Action step)
        => Assert.Contains(words, Assert.Throws<DomainException>(step).Message, StringComparison.Ordinal);
}
