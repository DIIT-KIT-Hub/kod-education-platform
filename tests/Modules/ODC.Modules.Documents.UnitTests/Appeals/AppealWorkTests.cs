using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Commands.CloseAppeal;
using ODC.Modules.Documents.Appeals.Commands.CreateAppealTopic;
using ODC.Modules.Documents.Appeals.Commands.CreateNonWorkingDay;
using ODC.Modules.Documents.Appeals.Commands.DeleteAppealTopic;
using ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;
using ODC.Modules.Documents.Appeals.Commands.LinkAppealAnswer;
using ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;
using ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;
using ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Dtos;
using ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Registration.Dtos;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Appeals;

/// <summary>
/// The life of a citizen's appeal: its registration, extension, answer, sending on, closing and return to work.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class AppealWorkTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Who decides to extend an appeal.
    /// </summary>
    private const string Head = "Директор Мороз М. М.";

    [Fact]
    public async Task Every_kind_is_numbered_in_a_journal_of_its_own()
    {
        var first = await CardAsync(Manager, await TakeAsync(Manager, Received(World.World.A)));
        var second = await CardAsync(Manager, await TakeAsync(Manager, Received(World.World.A)));
        var request = await CardAsync(Manager, await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest)));

        Assert.Equal(["ЗА-2026/000001", "ЗА-2026/000002", "ЗІ-2026/000001"], new[] { first.Index, second.Index, request.Index });
        Assert.Equal((AppealState.Registered, new DateOnly(2026, 11, 21)), (first.State, first.DueOn));
        Assert.Equal(new DateOnly(2026, 10, 28), request.DueOn);
        Assert.Equal(3, World.Audit.Entries.Count(static e => e.Action == AuditActions.AppealRegistered));
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains(Applicant, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task A_journal_of_the_organization_s_own_may_have_the_code_and_the_name_of_one_of_the_appeals()
    {
        var seeded = BuiltInAppealJournals.All.Single(static j => j.Id == BuiltInAppealJournals.Of(AppealKind.Statement));
        await using (var db = World.OpenContext())
        {
            db.Add(new RegistrationJournal(seeded.Code, seeded.Name, DocumentFlow.Incoming));
            await db.SaveChangesAsync(Token);
        }

        // Taken among the journals of documents now, and the appeals go on in theirs.
        Assert.Equal(ErrorType.Conflict, (await Member(World.RegistrarA).SendAsync(new CreateRegistrationJournalCommand(seeded.Code, "Інший", DocumentFlow.Incoming, new RegistrationJournalSettingsDto(null, 100, true, [])))).Failure());
        Assert.Equal("ЗА-2026/000001", (await CardAsync(Manager, await TakeAsync(Manager, Received(World.World.A)))).Index);
    }

    [Fact]
    public async Task An_anonymous_appeal_is_registered_and_set_aside()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA) with { IsAnonymous = true });

        var card = await CardAsync(Manager, id);
        Assert.Equal(AppealState.NotConsidered, card.State);
        Assert.Null(card.Applicant);
        Assert.Null(card.Executor);
        Assert.Equal(ErrorType.Validation, (await AssignAsync(Manager, id, World.World.A, World.ReaderA)).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new ReopenAppealCommand(id, "Причина", card.Revision))).Failure());
    }

    [Fact]
    public async Task An_appeal_without_a_name_or_with_a_wrong_unit_is_refused()
    {
        AppealRegistrationRequestDto[] wrong =
        [
            Received(World.World.A) with { ApplicantName = null },
            Received(World.World.B),
            Received(World.World.A) with { ResponsibleUnitId = World.World.B.Id },
            Received(World.World.A, World.OutsiderA),
            Received(World.World.A) with { TopicId = Guid.NewGuid() },
            Received(World.World.A) with { Way = AppealWay.Forwarded },
            Received(World.World.A, kind: AppealKind.InformationRequest) with { IsUrgent = true, ReceivedTime = new TimeOnly(23, 0) },
        ];

        foreach (var request in wrong)
        {
            Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new RegisterAppealCommand(request))).Failure());
        }

        // The division's registrar registers for the division alone.
        Assert.Equal(ErrorType.Validation, (await Member(ManagerHr).SendAsync(new RegisterAppealCommand(Received(World.World.A)))).Failure());
    }

    [Fact]
    public async Task An_earlier_appeal_of_the_same_person_about_the_same_is_hinted_at()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));

        var found = (await Member(Manager).SendAsync(new FindAppealDuplicatesQuery("приклад  оксана іванівна", "РЕМОНТ дороги"))).Ok();
        Assert.Equal(id, Assert.Single(found).Id);
        Assert.Empty((await Member(Manager).SendAsync(new FindAppealDuplicatesQuery(Applicant, "Інша тема"))).Ok());

        // Not of a unit the registrar does not manage.
        Assert.Empty((await Member(ManagerHr).SendAsync(new FindAppealDuplicatesQuery(Applicant, "Ремонт дороги"))).Ok());
    }

    [Fact]
    public async Task A_deadline_is_extended_to_the_longest_one_by_whoever_decides_it()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        Assert.Equal(new DateOnly(2026, 12, 5), (await CardAsync(Manager, id)).Rights.ExtendUntil);

        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 12, 6), Today)).Failure());
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 11, 21), Today)).Failure());
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 12, 1), Today.AddDays(1))).Failure());
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 12, 5), Today, decidedBy: null)).Failure());
        Assert.True((await ExtendAsync(id, new DateOnly(2026, 12, 5), Today)).IsSuccess);

        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Extended, new DateOnly(2026, 12, 5), Today), (card.State, card.DueOn, card.InformedOn!.Value));
        Assert.Equal(Head, card.ExtensionDecidedBy);
        Assert.Null(card.ExtensionGround);

        // The fifth of December is a Saturday.
        Assert.Equal(new DateOnly(2026, 12, 4), card.LastWorkingDay);
        Assert.Null(card.Rights.ExtendUntil);
    }

    [Fact]
    public async Task An_appeal_is_extended_after_its_deadline_only_when_the_applicant_was_told_before()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        Pass(TimeSpan.FromDays(33));

        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 12, 5), new DateOnly(2026, 11, 22))).Failure());
        Assert.True((await ExtendAsync(id, new DateOnly(2026, 12, 5), new DateOnly(2026, 11, 21))).IsSuccess);
    }

    [Fact]
    public async Task A_request_is_extended_once_when_the_person_was_told_within_five_working_days()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));
        var rights = (await CardAsync(Manager, id)).Rights;
        Assert.Equal((new DateOnly(2026, 11, 18), new DateOnly(2026, 10, 28)), (rights.ExtendUntil!.Value, rights.ExtensionNoticeBy!.Value));
        Assert.Null(rights.ShortenUntil);

        // The seventh working day: a notice of the fifth is written down late, one of the sixth never.
        Pass(TimeSpan.FromDays(9));
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 11, 10), Today.AddDays(7))).Failure());
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 11, 10), Today.AddDays(8), RequestExtensionGround.LargeVolume)).Failure());
        Assert.True((await ExtendAsync(id, new DateOnly(2026, 11, 10), Today.AddDays(7), RequestExtensionGround.LargeVolume)).IsSuccess);

        var card = await CardAsync(Manager, id);
        Assert.Equal((RequestExtensionGround.LargeVolume, new DateOnly(2026, 11, 10)), (card.ExtensionGround!.Value, card.DueOn));
        Assert.Null(card.ExtensionDecidedBy);
        Assert.Null(card.Rights.ExtendUntil);
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 11, 18), Today.AddDays(7), RequestExtensionGround.LargeVolume)).Failure());
    }

    [Fact]
    public async Task An_urgent_request_is_never_extended()
    {
        var urgent = Received(World.World.A, kind: AppealKind.InformationRequest) with { IsUrgent = true, ReceivedOn = Today.AddDays(-1), ReceivedTime = new TimeOnly(10, 0) };
        var id = await TakeAsync(Manager, urgent);

        Assert.Null((await CardAsync(Manager, id)).Rights.ExtendUntil);
        Assert.Equal(ErrorType.Validation, (await ExtendAsync(id, new DateOnly(2026, 11, 10), Today, RequestExtensionGround.SearchInManyData)).Failure());
    }

    [Fact]
    public async Task The_deadline_of_an_appeal_is_shortened_and_that_of_a_request_never()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var request = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));
        Assert.Equal(new DateOnly(2026, 11, 20), (await CardAsync(Manager, id)).Rights.ShortenUntil);

        Assert.Equal(ErrorType.Validation, (await ShortenAsync(id, Today.AddDays(-1))).Failure());
        Assert.Equal(ErrorType.Validation, (await ShortenAsync(id, new DateOnly(2026, 11, 21))).Failure());
        Assert.Equal(ErrorType.Validation, (await ShortenAsync(request, Today.AddDays(1))).Failure());
        Assert.True((await ShortenAsync(id, Today.AddDays(9))).IsSuccess);

        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Registered, Today.AddDays(9)), (card.State, card.DueOn));
        Assert.Equal((AppealActionKind.Shortened, Today.AddDays(9)), (card.Timeline[^1].Kind, card.Timeline[^1].Day!.Value));
        Assert.Contains(AuditActions.AppealShortened, World.Audit.Actions());
    }

    [Fact]
    public async Task An_appeal_is_sent_on_and_a_late_one_is_marked_late()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var other = await TakeAsync(Manager, Received(World.World.A));
        Assert.True((await RedirectAsync(id, Today)).IsSuccess);
        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Redirected, AppealOutcome.Redirected, "Міська рада"), (card.State, card.Outcome!.Value, card.RedirectedTo));
        Assert.True(card.IsInTime);
        Assert.Equal(Today, card.RedirectInformedOn);

        // Sent on in time and written down later, and sent on after the five days.
        var late = await TakeAsync(Manager, Received(World.World.A));
        Pass(TimeSpan.FromDays(6));
        Assert.True((await RedirectAsync(other, Today.AddDays(5))).IsSuccess);
        Assert.True((await CardAsync(Manager, other)).IsInTime);
        Assert.True((await RedirectAsync(late, Today.AddDays(6))).IsSuccess);
        Assert.False((await CardAsync(Manager, late)).IsInTime);
    }

    [Fact]
    public async Task A_signed_document_answers_the_appeal_and_its_manager_closes_it()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.AuthorA));
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await Member(World.AuthorA).SendAsync(new LinkAppealAnswerCommand(id, document, await AppealRevisionAsync(id)))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await CloseAsync(Manager, id, Today)).Failure());

        Assert.True((await SignAsync(World.SignerA, document)).IsSuccess);
        var answered = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Answered, Today, document), (answered.State, answered.AnsweredOn!.Value, answered.Answer!.Id));
        Assert.Contains(AuditActions.AppealAnswered, World.Audit.Actions());

        Assert.True((await Member(Manager).SendAsync(new CloseAppealCommand(id, AppealOutcome.Explained, null, null, answered.Revision))).IsSuccess);
        var closed = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Closed, AppealOutcome.Explained), (closed.State, closed.Outcome!.Value));
        Assert.True(closed.IsInTime);
    }

    [Fact]
    public async Task A_refused_document_answers_nothing()
    {
        // Review R9-E01: a refusal ends the route like the last signature does.
        var id = await TakeAsync(Manager, Received(World.World.A, World.AuthorA));
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await LinkAsync(World.AuthorA, id, document)).IsSuccess);

        await RefuseAsync(document, World.SignerA);
        await SettleAsync();

        var card = await CardAsync(Manager, id);
        Assert.Equal(AppealState.InWork, card.State);
        Assert.Null(card.AnsweredOn);
        Assert.DoesNotContain(AuditActions.AppealAnswered, World.Audit.Actions());

        // Corrected and signed, it does answer.
        Pass(TimeSpan.FromMinutes(1));
        await CorrectAsync(document, "Відповідь", submit: true, World.SignerA);
        Assert.True((await SignAsync(World.SignerA, document)).IsSuccess);
        await SettleAsync();
        Assert.Equal(AppealState.Answered, (await CardAsync(Manager, id)).State);
    }

    [Fact]
    public async Task A_document_refused_before_it_is_chosen_answers_nothing_even_in_the_archive()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var document = await RegisterAsync(submit: true, World.SignerA);
        await RefuseAsync(document, World.SignerA);

        Assert.True((await LinkAsync(Manager, id, document)).IsSuccess);
        Assert.Equal(AppealState.Registered, (await CardAsync(Manager, id)).State);

        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
                static s => s.SetProperty(static d => d.Status, DocumentStatus.Archived).SetProperty(static d => d.ArchivedFrom, DocumentStatus.Rejected),
                Token);
        }

        await SettleAsync();
        Assert.Equal(AppealState.Registered, (await CardAsync(Manager, id)).State);
        Assert.True((await LinkAsync(Manager, id, document)).IsSuccess);
        Assert.Equal(AppealState.Registered, (await CardAsync(Manager, id)).State);
    }

    [Fact]
    public async Task An_annulled_document_is_no_answer_and_an_archived_signed_one_is()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await SignAsync(World.SignerA, document)).IsSuccess);
        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
                static s => s.SetProperty(static d => d.Status, DocumentStatus.Annulled).SetProperty(static d => d.AnnulledAt, static d => d.CompletedAt),
                Token);
        }

        Assert.Equal(ErrorType.Validation, (await LinkAsync(Manager, id, document)).Failure());

        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
                static s => s
                    .SetProperty(static d => d.Status, DocumentStatus.Archived)
                    .SetProperty(static d => d.ArchivedFrom, DocumentStatus.Signed)
                    .SetProperty(static d => d.AnnulledAt, (DateTimeOffset?)null),
                Token);
        }

        Assert.True((await LinkAsync(Manager, id, document)).IsSuccess);
        Assert.Equal(AppealState.Answered, (await CardAsync(Manager, id)).State);
    }

    [Fact]
    public async Task A_document_signed_elsewhere_or_before_the_receipt_is_no_answer()
    {
        // Review R9-E08: the first one would never be signed here, the second answered before anybody asked.
        var imported = await RegisterAsync(submit: false, World.SignerA);
        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == imported).ExecuteUpdateAsync(
                static s => s.SetProperty(static d => d.Status, DocumentStatus.Signed).SetProperty(static d => d.Origin, DocumentOrigin.Imported),
                Token);
        }

        var older = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await SignAsync(World.SignerA, older)).IsSuccess);
        Pass(TimeSpan.FromDays(1));
        var id = await TakeAsync(Manager, Received(World.World.A) with { ReceivedOn = Today.AddDays(1) });

        Assert.Equal(ErrorType.Validation, (await LinkAsync(Manager, id, imported)).Failure());
        Assert.Equal(ErrorType.Validation, (await LinkAsync(Manager, id, older)).Failure());
        var card = await CardAsync(Manager, id);
        Assert.Equal(AppealState.Registered, card.State);
        Assert.Null(card.Answer);
    }

    [Fact]
    public async Task An_urgent_request_is_closed_and_sent_on_with_the_time_it_was_done()
    {
        // Review R9-E12: its deadline is counted in hours, so the day alone made an answer in time a late one.
        var urgent = Received(World.World.A, kind: AppealKind.InformationRequest) with { IsUrgent = true, ReceivedOn = Today.AddDays(-1), ReceivedTime = new TimeOnly(10, 0) };
        var answered = await TakeAsync(Manager, urgent);
        var late = await TakeAsync(Manager, urgent);
        var sent = await TakeAsync(Manager, urgent);

        // The deadline is the next day at ten in the morning; the answers are written down in the evening.
        World.Clock.Now = new DateTimeOffset(2026, 10, 22, 17, 0, 0, TimeSpan.Zero);
        var day = Today.AddDays(1);
        Assert.Equal(ErrorType.Validation, (await CloseAsync(Manager, answered, day)).Failure());
        Assert.Equal(ErrorType.Validation, (await CloseAsync(answered, Today.AddDays(-1), new TimeOnly(9, 59))).Failure());
        Assert.Equal(ErrorType.Validation, (await CloseAsync(answered, day, new TimeOnly(20, 1))).Failure());
        Assert.True((await CloseAsync(answered, day, new TimeOnly(9, 30))).IsSuccess);
        Assert.True((await CloseAsync(late, day, new TimeOnly(10, 1))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await RedirectAsync(sent, day)).Failure());
        Assert.True((await RedirectAsync(sent, day, new TimeOnly(9, 30))).IsSuccess);

        Assert.True((await CardAsync(Manager, answered)).IsInTime);
        Assert.False((await CardAsync(Manager, late)).IsInTime);
        Assert.True((await CardAsync(Manager, sent)).IsInTime);
    }

    [Fact]
    public async Task A_received_document_is_no_answer()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var letter = await ReceiveAsync("12");

        Assert.Equal(ErrorType.Validation, (await Member(Manager).SendAsync(new LinkAppealAnswerCommand(id, letter, await AppealRevisionAsync(id)))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Manager).SendAsync(new LinkAppealAnswerCommand(id, Guid.NewGuid(), await AppealRevisionAsync(id)))).Failure());
    }

    [Fact]
    public async Task Closing_without_a_document_needs_the_day_and_a_reopened_appeal_keeps_its_deadline()
    {
        var id = await TakeAsync(Manager, Received(World.World.A, World.ReaderA));
        Assert.Equal(ErrorType.Validation, (await CloseAsync(Manager, id, null)).Failure());
        Assert.Equal(ErrorType.Validation, (await CloseAsync(Manager, id, Today.AddDays(1))).Failure());
        Assert.True((await CloseAsync(Manager, id, Today)).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await AssignAsync(Manager, id, World.World.A, null)).Failure());

        Assert.True((await Member(Manager).SendAsync(new ReopenAppealCommand(id, "Заявник надіслав уточнення", await AppealRevisionAsync(id)))).IsSuccess);
        var card = await CardAsync(Manager, id);
        Assert.Equal((AppealState.InWork, new DateOnly(2026, 11, 21)), (card.State, card.DueOn));
        Assert.Null(card.AnsweredOn);
        Assert.Null(card.Outcome);
        Assert.Equal([AppealActionKind.Registered, AppealActionKind.Assigned, AppealActionKind.Closed, AppealActionKind.Reopened], card.Timeline.Select(static a => a.Kind));
    }

    [Fact]
    public async Task A_change_of_what_another_person_changed_meanwhile_is_refused()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var shown = await AppealRevisionAsync(id);
        Assert.True((await AssignAsync(Manager, id, World.World.A, World.ReaderA)).IsSuccess);

        var stale = await Member(Manager).SendAsync(new CloseAppealCommand(id, AppealOutcome.Refused, Today, "Поштою", shown));

        Assert.Equal(ErrorType.Conflict, stale.Failure());
        Assert.Equal(AppealState.InWork, (await CardAsync(Manager, id)).State);
    }

    [Fact]
    public async Task Topics_and_days_nobody_works_are_unique_and_a_topic_in_use_stays()
    {
        var topic = (await Member(Manager).SendAsync(new CreateAppealTopicCommand("Дороги", 10))).Ok();
        Assert.Equal("appeal_topic_taken", (await Member(Manager).SendAsync(new CreateAppealTopicCommand("дороги", 20))).Error?.Code);
        _ = await TakeAsync(Manager, Received(World.World.A) with { TopicId = topic });
        Assert.Equal("appeal_topic_in_use", (await Member(Manager).SendAsync(new DeleteAppealTopicCommand(topic))).Error?.Code);

        Assert.True((await Member(Manager).SendAsync(new CreateNonWorkingDayCommand(new DateOnly(2026, 10, 26), "Вихідний"))).IsSuccess);
        Assert.Equal("non_working_day_taken", (await Member(Manager).SendAsync(new CreateNonWorkingDayCommand(new DateOnly(2026, 10, 26), "Інший"))).Error?.Code);
        var request = await TakeAsync(Manager, Received(World.World.A, kind: AppealKind.InformationRequest));
        Assert.Equal(new DateOnly(2026, 10, 29), (await CardAsync(Manager, request)).DueOn);
    }

    [Fact]
    public async Task Topics_added_at_the_same_moment_never_pass_the_limit_together()
    {
        await FillAsync(Enumerable.Range(1, AppealTopic.MaxTopics - 1).Select(static i => new AppealTopic($"Тема {i}", i)));

        var results = await SendAtOnceAsync(Manager, static i => new CreateAppealTopicCommand($"Нова тема {i}", 500));

        AssertOneFits(results, AppealCatalogDesk.TopicLimitErrorCode);
        Assert.Equal(AppealTopic.MaxTopics, await World.Db.Set<AppealTopic>().CountAsync(Token));
    }

    [Fact]
    public async Task An_answer_annulled_before_the_closing_closes_nothing()
    {
        var id = await TakeAsync(Manager, Received(World.World.A));
        var document = await RegisterAsync(submit: true, World.SignerA);
        Assert.True((await LinkAsync(Manager, id, document)).IsSuccess);
        Assert.True((await SignAsync(World.SignerA, document)).IsSuccess);
        await SettleAsync();
        var answered = await CardAsync(Manager, id);
        Assert.Equal((AppealState.Answered, true), (answered.State, answered.Rights.CanClose));
        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
                static s => s.SetProperty(static d => d.Status, DocumentStatus.Annulled).SetProperty(static d => d.AnnulledAt, static d => d.CompletedAt),
                Token);
        }

        // Nor does the card offer what the server refuses (review R16-09).
        Assert.False((await CardAsync(Manager, id)).Rights.CanClose);
        Assert.False((await CloseAsync(Manager, id, null)).IsSuccess);

        // An annulled answer that went to the archive has the state of an archived document and is annulled all the same.
        await using (var db = World.OpenContext())
        {
            _ = await db.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(
                static s => s.SetProperty(static d => d.Status, DocumentStatus.Archived).SetProperty(static d => d.ArchivedFrom, (DocumentStatus?)DocumentStatus.Annulled),
                Token);
        }

        Assert.False((await CardAsync(Manager, id)).Rights.CanClose);
        Assert.False((await CloseAsync(Manager, id, null)).IsSuccess);
    }

    private async Task<Result> ExtendAsync(Guid id, DateOnly dueOn, DateOnly informedOn, RequestExtensionGround? ground = null, string? decidedBy = Head)
        => await Member(Manager).SendAsync(new ExtendAppealCommand(id, new AppealExtension(dueOn, "Потрібне обстеження", informedOn, ground, decidedBy), await AppealRevisionAsync(id)));

    private async Task<Result> ShortenAsync(Guid id, DateOnly dueOn)
        => await Member(Manager).SendAsync(new ShortenAppealCommand(id, dueOn, "Прохання заявника", await AppealRevisionAsync(id)));

    private async Task<Result> RedirectAsync(Guid id, DateOnly day, TimeOnly? time = null)
        => await Member(Manager).SendAsync(new RedirectAppealCommand(id, "Міська рада", day, day, "Дорога належить місту", await AppealRevisionAsync(id), time));

    private async Task<Result> CloseAsync(Guid id, DateOnly answeredOn, TimeOnly time)
        => await Member(Manager).SendAsync(new CloseAppealCommand(id, AppealOutcome.Satisfied, answeredOn, "Телефоном", await AppealRevisionAsync(id), time));

    private async Task<Result> LinkAsync(User actor, Guid id, Guid document)
        => await Member(actor).SendAsync(new LinkAppealAnswerCommand(id, document, await AppealRevisionAsync(id)));

    private async Task SettleAsync()
    {
        await using var db = World.OpenContext();
        _ = await World.As(Manager, db).Get<AppealAnswers>().SettleAsync(null, Token);
    }
}
