using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// A citizen's appeal or a request for public information: who turned, what about, by when it is answered and what came of
/// it. The answer itself is an ordinary document of the cabinet. Every change moves <see cref="Revision"/>, so the row
/// version covers its timeline and files too. The personal data of the applicant is masked in the audit trail and erased
/// some years after the appeal is closed (<see cref="Erase"/>); what the statistics count stays.
/// </summary>
public sealed class Appeal : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="ApplicantName"/>.
    /// </summary>
    public const int NameMaxLength = 200;

    /// <summary>
    /// Maximum length of <see cref="ApplicantAddress"/>.
    /// </summary>
    public const int AddressMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="ApplicantPhone"/>.
    /// </summary>
    public const int PhoneMaxLength = 50;

    /// <summary>
    /// Maximum length of <see cref="ApplicantEmail"/>.
    /// </summary>
    public const int EmailMaxLength = 256;

    /// <summary>
    /// Maximum length of <see cref="SocialCategory"/>.
    /// </summary>
    public const int CategoryMaxLength = 200;

    /// <summary>
    /// Maximum length of <see cref="Subject"/>.
    /// </summary>
    public const int SubjectMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="Summary"/>.
    /// </summary>
    public const int SummaryMaxLength = 4000;

    /// <summary>
    /// Maximum length of the name of another body (<see cref="ForwardedBy"/>, <see cref="RedirectedTo"/>).
    /// </summary>
    public const int BodyMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="ForwardedNumber"/>.
    /// </summary>
    public const int NumberMaxLength = 100;

    /// <summary>
    /// Maximum length of a reason or a note of the timeline.
    /// </summary>
    public const int NoteMaxLength = 1000;

    /// <summary>
    /// Maximum length of who decided (<see cref="ExtensionDecidedBy"/>, <see cref="SetAsideDecidedBy"/>): a post and a name.
    /// </summary>
    public const int DecidedByMaxLength = 200;

    /// <summary>
    /// The most received documents of one appeal.
    /// </summary>
    public const int MaxFiles = 20;

    /// <summary>
    /// The timeline.
    /// </summary>
    private readonly List<AppealAction> _actions = [];

    /// <summary>
    /// The received documents.
    /// </summary>
    private readonly List<AppealFile> _files = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Appeal"/> class: it is registered, and an anonymous one is set aside at
    /// once.
    /// </summary>
    /// <param name="facts">What the registrar wrote down.</param>
    /// <param name="stamp">Its place in the journal.</param>
    /// <param name="deadline">When it is answered by.</param>
    /// <param name="registrationUnitId">The unit that registers it.</param>
    /// <param name="registrarId">Who registers it.</param>
    /// <param name="moment">When.</param>
    internal Appeal(AppealFacts facts, RegistrationStamp stamp, AppealDeadline deadline, Guid registrationUnitId, Guid registrarId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(stamp);
        ArgumentNullException.ThrowIfNull(deadline);
        facts.Terms.Check(stamp.Day);
        if (facts.Terms.ReceivedAt > moment)
        {
            throw new DomainException(Texts.T("Час надходження ще не настав. Перевірте його."));
        }

        Kind = facts.Terms.Kind;
        ReceivedOn = facts.Terms.ReceivedOn;
        ReceivedAt = facts.Terms.IsUrgent ? facts.Terms.ReceivedAt?.ToUniversalTime() : null;
        IsSimple = facts.Terms.IsSimple;
        IsUrgent = facts.Terms.IsUrgent;
        IsCollective = facts.IsCollective;
        IsRepeated = facts.IsRepeated;
        IsAnonymous = facts.IsAnonymous;
        Way = facts.Way;
        if (Way == AppealWay.Forwarded)
        {
            ForwardedBy = Guard.Text(facts.ForwardedBy, BodyMaxLength, "Хто переслав звернення");
            ForwardedNumber = Guard.OptionalText(facts.ForwardedNumber, NumberMaxLength, "Номер супровідного листа");
        }

        Subject = Guard.Text(facts.Subject, SubjectMaxLength, "Короткий зміст звернення");
        Summary = Guard.OptionalText(facts.Summary, SummaryMaxLength, "Зміст звернення");
        TopicId = facts.TopicId;
        PreviousAppealId = facts.PreviousAppealId;
        Identify(facts.Applicant);

        JournalId = stamp.JournalId;
        Index = stamp.Index;
        RegisteredOn = stamp.Day;
        RegisteredAt = moment;
        RegisteredById = registrarId;
        RegistrationUnitId = registrationUnitId;
        ResponsibleUnitId = registrationUnitId;
        DueOn = deadline.Day;
        DueAt = deadline.At;

        // The five working days of an answer are those of the notice too. The very day is kept: a day off named later does not
        // move the day the person was to be told by.
        ExtensionNoticeBy = facts.Terms is { IsInformationRequest: true, IsUrgent: false } ? deadline.Day : null;
        State = AppealState.Registered;
        Revision = 1;
        Log(AppealActionKind.Registered, registrarId, moment);
        if (IsAnonymous)
        {
            State = AppealState.NotConsidered;
            SetAsideReason = AppealSetAsideReason.Anonymous;
            ClosedAt = moment;
        }
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Appeal"/> class for EF Core materialization.
    /// </summary>
    private Appeal()
    {
        Index = string.Empty;
        Subject = string.Empty;
    }

    /// <summary>
    /// Gets what it is.
    /// </summary>
    public AppealKind Kind { get; private set; }

    /// <summary>
    /// Gets a value indicating whether several people signed it.
    /// </summary>
    public bool IsCollective { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the applicant turned with it before.
    /// </summary>
    public bool IsRepeated { get; private set; }

    /// <summary>
    /// Gets a value indicating whether it names nobody: it is registered and not considered.
    /// </summary>
    public bool IsAnonymous { get; private set; }

    /// <summary>
    /// Gets a value indicating whether an appeal needs no additional study, so it is answered sooner.
    /// </summary>
    public bool IsSimple { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a request for information is urgent: it is answered within hours.
    /// </summary>
    public bool IsUrgent { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the work on it is watched.
    /// </summary>
    public bool IsControlled { get; private set; }

    /// <summary>
    /// Gets the full name of the applicant.
    /// </summary>
    [AuditMask]
    public string? ApplicantName { get; private set; }

    /// <summary>
    /// Gets the name of the applicant without everything but its letters and digits: an earlier appeal of theirs is found by it.
    /// </summary>
    [AuditIgnore]
    public string? ApplicantKey { get; private set; }

    /// <summary>
    /// Gets the address of the applicant.
    /// </summary>
    [AuditMask]
    public string? ApplicantAddress { get; private set; }

    /// <summary>
    /// Gets the phone number of the applicant.
    /// </summary>
    [AuditMask]
    public string? ApplicantPhone { get; private set; }

    /// <summary>
    /// Gets the e-mail address of the applicant.
    /// </summary>
    [AuditMask]
    public string? ApplicantEmail { get; private set; }

    /// <summary>
    /// Gets the social category the applicant named.
    /// </summary>
    [AuditMask]
    public string? SocialCategory { get; private set; }

    /// <summary>
    /// Gets how it came.
    /// </summary>
    public AppealWay Way { get; private set; }

    /// <summary>
    /// Gets the body that sent it on to the organization.
    /// </summary>
    public string? ForwardedBy { get; private set; }

    /// <summary>
    /// Gets the number of that body's letter.
    /// </summary>
    public string? ForwardedNumber { get; private set; }

    /// <summary>
    /// Gets the Kyiv day it was received.
    /// </summary>
    public DateOnly ReceivedOn { get; private set; }

    /// <summary>
    /// Gets the moment an urgent request was received.
    /// </summary>
    public DateTimeOffset? ReceivedAt { get; private set; }

    /// <summary>
    /// Gets the journal it is registered in.
    /// </summary>
    public Guid JournalId { get; private set; }

    /// <summary>
    /// Gets the registration index.
    /// </summary>
    public string Index { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the registration.
    /// </summary>
    public DateOnly RegisteredOn { get; private set; }

    /// <summary>
    /// Gets the moment of the registration.
    /// </summary>
    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>
    /// Gets who registered it.
    /// </summary>
    public Guid RegisteredById { get; private set; }

    /// <summary>
    /// Gets what it is about, without personal data: the statistics and the lists keep it.
    /// </summary>
    public string Subject { get; private set; }

    /// <summary>
    /// Gets what it says.
    /// </summary>
    [AuditMask]
    public string? Summary { get; private set; }

    /// <summary>
    /// Gets the topic.
    /// </summary>
    public Guid? TopicId { get; private set; }

    /// <summary>
    /// Gets the earlier appeal of the same person this one corrects or repeats.
    /// </summary>
    public Guid? PreviousAppealId { get; private set; }

    /// <summary>
    /// Gets the unit that registered it.
    /// </summary>
    public Guid RegistrationUnitId { get; private set; }

    /// <summary>
    /// Gets the unit that answers it.
    /// </summary>
    public Guid ResponsibleUnitId { get; private set; }

    /// <summary>
    /// Gets who carries it out.
    /// </summary>
    public Guid? ExecutorId { get; private set; }

    /// <summary>
    /// Gets who assigned it last.
    /// </summary>
    public Guid? AssignedById { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the deadline.
    /// </summary>
    public DateOnly DueOn { get; private set; }

    /// <summary>
    /// Gets the moment of the deadline.
    /// </summary>
    public DateTimeOffset DueAt { get; private set; }

    /// <summary>
    /// Gets where the work on it stands.
    /// </summary>
    public AppealState State { get; private set; }

    /// <summary>
    /// Gets the day the applicant was told that the deadline is extended; nothing until it is.
    /// </summary>
    public DateOnly? InformedOn { get; private set; }

    /// <summary>
    /// Gets the last day the person who asked for information is told that the answer takes longer, as it was counted at the
    /// registration; nothing for an appeal, for an urgent request and for one registered before the cabinet kept it
    /// (<see cref="LastNoticeDay"/>).
    /// </summary>
    public DateOnly? ExtensionNoticeBy { get; private set; }

    /// <summary>
    /// Gets the legal ground a request was extended on.
    /// </summary>
    public RequestExtensionGround? ExtensionGround { get; private set; }

    /// <summary>
    /// Gets who decided to extend an appeal: the head or their deputy.
    /// </summary>
    [AuditMask]
    public string? ExtensionDecidedBy { get; private set; }

    /// <summary>
    /// Gets why it is to be returned to the applicant, while the letter is not sent.
    /// </summary>
    public AppealReturnReason? ReturnPlanned { get; private set; }

    /// <summary>
    /// Gets why it was returned to the applicant.
    /// </summary>
    public AppealReturnReason? ReturnReason { get; private set; }

    /// <summary>
    /// Gets the day it was returned to the applicant.
    /// </summary>
    public DateOnly? ReturnedOn { get; private set; }

    /// <summary>
    /// Gets the body it was sent on to.
    /// </summary>
    public string? RedirectedTo { get; private set; }

    /// <summary>
    /// Gets the day it was sent on.
    /// </summary>
    public DateOnly? RedirectedOn { get; private set; }

    /// <summary>
    /// Gets the day the applicant was told that it was sent on.
    /// </summary>
    public DateOnly? RedirectInformedOn { get; private set; }

    /// <summary>
    /// Gets why it is not considered.
    /// </summary>
    public AppealSetAsideReason? SetAsideReason { get; private set; }

    /// <summary>
    /// Gets the head who decided not to consider it.
    /// </summary>
    [AuditMask]
    public string? SetAsideDecidedBy { get; private set; }

    /// <summary>
    /// Gets the day of that decision.
    /// </summary>
    public DateOnly? SetAsideDecidedOn { get; private set; }

    /// <summary>
    /// Gets the day the applicant was told of that decision.
    /// </summary>
    public DateOnly? SetAsideInformedOn { get; private set; }

    /// <summary>
    /// Gets the document that answers it.
    /// </summary>
    public Guid? AnswerDocumentId { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the answer.
    /// </summary>
    public DateOnly? AnsweredOn { get; private set; }

    /// <summary>
    /// Gets when the organization did what it owed: the answer was signed or given, or the appeal was sent on or returned.
    /// </summary>
    public DateTimeOffset? FulfilledAt { get; private set; }

    /// <summary>
    /// Gets the moment that was to be done by, when it is not <see cref="DueAt"/>: an appeal is sent on and returned sooner than
    /// it is answered.
    /// </summary>
    public DateTimeOffset? FinishBy { get; private set; }

    /// <summary>
    /// Gets what came of it.
    /// </summary>
    public AppealOutcome? Outcome { get; private set; }

    /// <summary>
    /// Gets when nothing more was to be done.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets when the personal data of the applicant was erased.
    /// </summary>
    public DateTimeOffset? ErasedAt { get; private set; }

    /// <summary>
    /// Gets the number of changes: whoever decides names the one they were shown.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Gets the timeline.
    /// </summary>
    public IReadOnlyCollection<AppealAction> Actions => _actions;

    /// <summary>
    /// Gets the received documents.
    /// </summary>
    public IReadOnlyCollection<AppealFile> Files => _files;

    /// <summary>
    /// Gets a value indicating whether it still waits for an answer.
    /// </summary>
    public bool IsOpen => State is AppealState.Registered or AppealState.InWork or AppealState.Extended;

    /// <summary>
    /// Gets a value indicating whether the organization did what it owed in time; nothing until it did.
    /// </summary>
    public bool? IsInTime => FulfilledAt is { } fulfilled ? fulfilled <= (FinishBy ?? DueAt) : null;

    /// <summary>
    /// Gets the last day it is returned by, while it is to be returned.
    /// </summary>
    public DateOnly? ReturnBy => ReturnPlanned is { } reason ? AppealDeadlines.ReturnBy(reason, ReceivedOn) : null;

    /// <summary>
    /// Gets the last day the person who asked for information is told of an extension; nothing for what is not extended so. Of a
    /// request registered before the cabinet kept that day it is its deadline, the same fifth working day.
    /// </summary>
    public DateOnly? LastNoticeDay
        => Kind == AppealKind.InformationRequest && !IsUrgent ? ExtensionNoticeBy ?? (InformedOn is null ? DueOn : null) : null;

    /// <summary>
    /// Gets a value indicating whether its deadline may be extended at all: an urgent request never is, another one once.
    /// </summary>
    public bool IsExtendable => IsOpen && (Kind != AppealKind.InformationRequest || (!IsUrgent && InformedOn is null));

    /// <summary>
    /// Whether its deadline passed without an answer.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>Whether it did.</returns>
    public bool IsOverdue(DateTimeOffset moment) => IsOpen && DueAt < moment;

    /// <summary>
    /// Gives it to a unit and, once it is known, a person.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="executorId">The person.</param>
    /// <param name="isControlled">Whether the work on it is watched.</param>
    /// <param name="note">What the person should know.</param>
    /// <param name="actorId">Who gives it.</param>
    /// <param name="moment">When.</param>
    internal void Assign(Guid unitId, Guid? executorId, bool isControlled, string? note, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        var text = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        ResponsibleUnitId = unitId;
        ExecutorId = executorId;
        AssignedById = actorId;
        IsControlled = isControlled;
        State = WorkState();
        Touch(AppealActionKind.Assigned, actorId, moment, text);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Assigned));
    }

    /// <summary>
    /// Extends the deadline. The day the applicant was told decides whether that was in time, not the day it is written down: a
    /// notice given in time may be entered later, a late one never.
    /// </summary>
    /// <param name="extension">How it is extended.</param>
    /// <param name="calendar">The working days.</param>
    /// <param name="actorId">Who extends it.</param>
    /// <param name="moment">When.</param>
    internal void Extend(AppealExtension extension, WorkCalendar calendar, Guid actorId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(extension);
        EnsureOpen();
        EnsureExtendable(extension);
        var day = extension.DueOn;
        var latest = AppealDeadlines.LongestOf(Kind, ReceivedOn, calendar);
        if (day <= DueOn || day > latest)
        {
            throw new DomainException(DueOn < latest
                ? Texts.T("Новий строк має бути від {0} до {1}.", Shown(DueOn.AddDays(1)), Shown(latest))
                : Texts.T("Строк уже найдовший з можливих, тому продовжити його не можна."));
        }

        var why = Guard.Text(extension.Reason, NoteMaxLength, "Причина продовження");
        CheckPast(extension.InformedOn, moment, Texts.T("День, коли повідомили заявника, має бути між надходженням звернення та сьогодні."));
        if (LastNoticeDay is { } noticeBy)
        {
            if (extension.InformedOn > noticeBy)
            {
                throw new DomainException(Texts.T("Повідомити про продовження можна було до {0}. Дайте відповідь на запит якнайшвидше.", Shown(noticeBy)));
            }

            ExtensionGround = extension.Ground;
        }
        else
        {
            if (extension.InformedOn > DueOn)
            {
                throw new DomainException(Texts.T("Повідомити про продовження можна було до {0}. Дайте відповідь на звернення якнайшвидше.", Shown(DueOn)));
            }

            ExtensionDecidedBy = Guard.Text(extension.DecidedBy, DecidedByMaxLength, "Хто вирішив продовжити строк");
        }

        var deadline = AppealDeadlines.EndOf(day);
        DueOn = deadline.Day;
        DueAt = deadline.At;
        InformedOn = extension.InformedOn;
        State = AppealState.Extended;
        Touch(AppealActionKind.Extended, actorId, moment, why, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Shortens the deadline of an appeal at the applicant's reasoned request (the law on citizens' appeals, article 20, part 2;
    /// checked 2026-12-26).
    /// </summary>
    /// <param name="day">The new last day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actorId">Who shortens it.</param>
    /// <param name="moment">When.</param>
    internal void Shorten(DateOnly day, string reason, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        if (Kind == AppealKind.InformationRequest)
        {
            throw new DomainException(Texts.T("Скоротити можна лише строк пропозиції, заяви або скарги."));
        }

        var today = DeadlineRules.DayOf(moment);
        if (DueOn <= today)
        {
            throw new DomainException(Texts.T("Строк спливає сьогодні або вже минув, тому скоротити його не можна."));
        }

        if (day < today || day >= DueOn)
        {
            throw new DomainException(Texts.T("Новий строк має бути від {0} до {1}.", Shown(today), Shown(DueOn.AddDays(-1))));
        }

        var why = Guard.Text(reason, NoteMaxLength, "Причина скорочення");
        var deadline = AppealDeadlines.EndOf(day);
        DueOn = deadline.Day;
        DueAt = deadline.At;
        Touch(AppealActionKind.Shortened, actorId, moment, why, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Marks it to be returned to the applicant, or takes the mark off. It stays open and its deadline stays: the mark only
    /// reminds of the shorter one.
    /// </summary>
    /// <param name="reason">Why it is to be returned, or <see langword="null"/> when it is not.</param>
    /// <param name="actorId">Who marks it.</param>
    /// <param name="moment">When.</param>
    internal void PlanReturn(AppealReturnReason? reason, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        EnsureReturnable();
        if (ReturnPlanned == reason)
        {
            return;
        }

        ReturnPlanned = reason;
        Touch(reason is null ? AppealActionKind.ReturnUnplanned : AppealActionKind.ReturnPlanned, actorId, moment, day: ReturnBy);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Records that it was returned to the applicant to be corrected, which closes it here. A late return is written down as
    /// late, never refused: the journal shows what happened (whether it may still be returned then is a lawyer's question).
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <param name="day">The day it was returned.</param>
    /// <param name="explanation">What the applicant was told: what is missing and how to correct it.</param>
    /// <param name="actorId">Who records it.</param>
    /// <param name="moment">When.</param>
    internal void Return(AppealReturnReason reason, DateOnly day, string explanation, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        EnsureReturnable();
        EnsureNoAnswer();
        CheckPast(day, moment, Texts.T("День повернення має бути між надходженням звернення та сьогодні."));
        var text = Guard.Text(explanation, NoteMaxLength, "Роз'яснення заявнику");
        ReturnReason = reason;
        ReturnedOn = day;
        FulfilledAt = EndOrNow(day, moment);
        FinishBy = AppealDeadlines.EndOf(AppealDeadlines.ReturnBy(reason, ReceivedOn)).At;
        Finish(AppealState.Returned, AppealOutcome.Returned, moment);
        Touch(AppealActionKind.Returned, actorId, moment, text, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Leaves it without consideration as the head decided: a repeated appeal that was answered on its merits, or a late
    /// complaint. An anonymous one is set aside as it is registered.
    /// </summary>
    /// <param name="decision">The decision.</param>
    /// <param name="actorId">Who records it.</param>
    /// <param name="moment">When.</param>
    internal void SetAside(AppealSettingAside decision, Guid actorId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(decision);
        EnsureOpen();
        EnsureNoAnswer();
        EnsureReason(decision);
        CheckPast(decision.DecidedOn, moment, Texts.T("День рішення має бути між надходженням звернення та сьогодні."));
        CheckPast(decision.InformedOn, moment, Texts.T("День, коли повідомили заявника, має бути між надходженням звернення та сьогодні."));
        if (decision.InformedOn < decision.DecidedOn)
        {
            throw new DomainException(Texts.T("Заявника повідомляють у день рішення або пізніше. Перевірте дати."));
        }

        var decidedBy = Guard.Text(decision.DecidedBy, DecidedByMaxLength, "Хто вирішив не розглядати");
        var text = Guard.Text(decision.Explanation, NoteMaxLength, "Пояснення");
        SetAsideReason = decision.Reason;
        SetAsideDecidedBy = decidedBy;
        SetAsideDecidedOn = decision.DecidedOn;
        SetAsideInformedOn = decision.InformedOn;
        PreviousAppealId = decision.PreviousAppealId ?? PreviousAppealId;
        Finish(AppealState.NotConsidered, null, moment);
        Touch(AppealActionKind.SetAside, actorId, moment, text, decision.DecidedOn);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Sends it on to the body it belongs to, which closes it here. One sent on late is written down as late, never refused.
    /// </summary>
    /// <param name="addressee">The body.</param>
    /// <param name="day">The day it was sent on.</param>
    /// <param name="informedOn">The day the applicant was told.</param>
    /// <param name="note">Why the matter is not the organization's.</param>
    /// <param name="calendar">The working days.</param>
    /// <param name="actorId">Who sends it on.</param>
    /// <param name="moment">When it is recorded.</param>
    /// <param name="time">The Kyiv time it was sent on; an urgent request needs it.</param>
    internal void Redirect(string addressee, DateOnly day, DateOnly informedOn, string note, WorkCalendar calendar, Guid actorId, DateTimeOffset moment, TimeOnly? time = null)
    {
        EnsureOpen();
        EnsureNoAnswer();
        CheckPast(day, moment, Texts.T("День пересилання має бути між надходженням звернення та сьогодні."));
        CheckPast(informedOn, moment, Texts.T("День, коли повідомили заявника, має бути між надходженням звернення та сьогодні."));
        var body = Guard.Text(addressee, BodyMaxLength, "Кому переслано");
        var text = Guard.Text(note, NoteMaxLength, "Чому це питання не ваше");
        var fulfilled = MomentOf(day, time, moment);
        var last = AppealDeadlines.EndOf(AppealDeadlines.RedirectBy(Kind, ReceivedOn, calendar)).At;
        RedirectedTo = body;
        RedirectedOn = day;
        RedirectInformedOn = informedOn;
        FulfilledAt = fulfilled;

        // The hours of an urgent request go on until it is sent on.
        FinishBy = IsUrgent && DueAt < last ? DueAt : last;
        Finish(AppealState.Redirected, AppealOutcome.Redirected, moment);
        Touch(AppealActionKind.Redirected, actorId, moment, text, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Names the document that answers it. One that is signed already answers it at once; another one as soon as it is.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="completedAt">When its route was completed; nothing while it is not signed or approved.</param>
    /// <param name="actorId">Who names it.</param>
    /// <param name="moment">When.</param>
    internal void LinkAnswer(Guid documentId, DateTimeOffset? completedAt, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        if (completedAt is { } signed && (DeadlineRules.DayOf(signed) < ReceivedOn || signed < ReceivedAt))
        {
            throw new DomainException(Texts.T("Цей документ підписали ще до того, як надійшло звернення, тому відповіддю на нього він бути не може."));
        }

        AnswerDocumentId = documentId;
        Touch(AppealActionKind.AnswerLinked, actorId, moment);
        if (completedAt is { } completed)
        {
            CompleteAnswer(completed, moment);
        }
    }

    /// <summary>
    /// Takes the chosen answer off while it is not signed.
    /// </summary>
    /// <param name="actorId">Who takes it off.</param>
    /// <param name="moment">When.</param>
    internal void UnlinkAnswer(Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        if (AnswerDocumentId is null)
        {
            return;
        }

        AnswerDocumentId = null;
        Touch(AppealActionKind.AnswerUnlinked, actorId, moment);
    }

    /// <summary>
    /// Records that the document that answers it is signed (or approved, when its route has no signer).
    /// </summary>
    /// <param name="completedAt">When its route was completed.</param>
    /// <param name="moment">Now.</param>
    /// <returns>Whether anything changed: a second delivery changes nothing.</returns>
    internal bool CompleteAnswer(DateTimeOffset completedAt, DateTimeOffset moment)
    {
        if (!IsOpen || AnswerDocumentId is null)
        {
            return false;
        }

        ReturnPlanned = null;
        FulfilledAt = completedAt;
        AnsweredOn = DeadlineRules.DayOf(completedAt);
        State = AppealState.Answered;
        Touch(AppealActionKind.Answered, null, moment, day: AnsweredOn);
        Raise(new AppealProgressed(Id, null, AppealStep.Changed));
        return true;
    }

    /// <summary>
    /// Closes it with an outcome: after the signed answer, or without a document when the answer was given another way.
    /// </summary>
    /// <param name="outcome">What came of it.</param>
    /// <param name="answeredOn">The day of an answer given without a document of the cabinet.</param>
    /// <param name="note">How the answer was given; required without a document.</param>
    /// <param name="actorId">Who closes it.</param>
    /// <param name="moment">When.</param>
    /// <param name="answeredTime">The Kyiv time of such an answer; an urgent request needs it.</param>
    internal void Close(AppealOutcome outcome, DateOnly? answeredOn, string? note, Guid actorId, DateTimeOffset moment, TimeOnly? answeredTime = null)
    {
        var text = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        if (outcome == AppealOutcome.Returned)
        {
            throw new DomainException(Texts.T("Щоб записати повернення, скористайтеся дією «Повернути заявнику»."));
        }

        if (State != AppealState.Answered)
        {
            EnsureOpen();
            EnsureNoAnswer();
            if (answeredOn is not { } day || text is null)
            {
                throw new DomainException(Texts.T("Щоб закрити звернення без документа-відповіді, вкажіть день відповіді та як її надали."));
            }

            CheckPast(day, moment, Texts.T("День відповіді має бути між надходженням звернення та сьогодні."));
            FulfilledAt = MomentOf(day, answeredTime, moment);
            AnsweredOn = day;
        }

        Finish(AppealState.Closed, outcome, moment);
        Touch(AppealActionKind.Closed, actorId, moment, text, AnsweredOn);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Takes it back to work. The deadline stays as it was: a second look gives no new time. An anonymous one, and one whose
    /// applicant is erased, stays closed.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <param name="actorId">Who takes it back.</param>
    /// <param name="moment">When.</param>
    internal void Reopen(string reason, Guid actorId, DateTimeOffset moment)
    {
        if (IsOpen || IsAnonymous)
        {
            throw new DomainException(Texts.T("Повернути до роботи можна лише завершене звернення, крім анонімного."));
        }

        if (ErasedAt is not null)
        {
            throw new DomainException(Texts.T("Дані заявника вилучено, тому повернути звернення до роботи не можна."));
        }

        var why = Guard.Text(reason, NoteMaxLength, "Причина повернення");
        AnswerDocumentId = null;
        AnsweredOn = null;
        FulfilledAt = null;
        FinishBy = null;
        RedirectedTo = null;
        RedirectedOn = null;
        RedirectInformedOn = null;
        ReturnReason = null;
        ReturnedOn = null;
        SetAsideReason = null;
        SetAsideDecidedBy = null;
        SetAsideDecidedOn = null;
        SetAsideInformedOn = null;
        Outcome = null;
        ClosedAt = null;
        State = WorkState();
        Touch(AppealActionKind.Reopened, actorId, moment, why);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Assigned));
    }

    /// <summary>
    /// Adds a received document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="actorId">Who adds it.</param>
    /// <param name="moment">When.</param>
    internal void LinkFile(Guid documentId, Guid actorId, DateTimeOffset moment)
    {
        EnsureNotErased();
        if (_files.Exists(f => f.DocumentId == documentId))
        {
            return;
        }

        if (_files.Count >= MaxFiles)
        {
            throw new DomainException(Texts.T("До звернення можна додати не більше {0} документів.", MaxFiles));
        }

        _files.Add(new AppealFile(Id, documentId, actorId, moment));
        Touch(AppealActionKind.FileLinked, actorId, moment);
    }

    /// <summary>
    /// Takes a received document off; the document itself stays where it is registered.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="actorId">Who takes it off.</param>
    /// <param name="moment">When.</param>
    internal void UnlinkFile(Guid documentId, Guid actorId, DateTimeOffset moment)
    {
        if (_files.RemoveAll(f => f.DocumentId == documentId) > 0)
        {
            Touch(AppealActionKind.FileUnlinked, actorId, moment);
        }
    }

    /// <summary>
    /// Erases the personal data of the applicant with what was written about them. Everything the statistics count stays.
    /// </summary>
    /// <param name="actorId">Who erases it, or <see langword="null"/> when its time came.</param>
    /// <param name="moment">When.</param>
    internal void Erase(Guid? actorId, DateTimeOffset moment)
    {
        if (ClosedAt is null)
        {
            throw new DomainException(Texts.T("Вилучити персональні дані можна лише після закриття звернення."));
        }

        if (ErasedAt is not null)
        {
            return;
        }

        ApplicantName = null;
        ApplicantKey = null;
        ApplicantAddress = null;
        ApplicantPhone = null;
        ApplicantEmail = null;
        SocialCategory = null;
        Summary = null;
        foreach (var action in _actions)
        {
            action.Erase();
        }

        ErasedAt = moment;
        Touch(AppealActionKind.Erased, actorId, moment);
    }

    /// <summary>
    /// Writes a day into a message.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    private static string Shown(DateOnly day) => day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// The moment something done on a day counts from: its end, or now on the day itself.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="moment">Now.</param>
    /// <returns>The moment.</returns>
    private static DateTimeOffset EndOrNow(DateOnly day, DateTimeOffset moment)
    {
        var end = DeadlineRules.EndOf(day);
        return end < moment ? end : moment;
    }

    /// <summary>
    /// The state of an appeal somebody works on, or nobody yet.
    /// </summary>
    /// <returns>The state.</returns>
    private AppealState WorkState()
    {
        if (InformedOn is not null)
        {
            return AppealState.Extended;
        }

        return ExecutorId is null ? AppealState.Registered : AppealState.InWork;
    }

    /// <summary>
    /// Ends the work on it: nothing is left to be returned.
    /// </summary>
    /// <param name="state">The last state.</param>
    /// <param name="outcome">What came of it.</param>
    /// <param name="moment">When.</param>
    private void Finish(AppealState state, AppealOutcome? outcome, DateTimeOffset moment)
    {
        ReturnPlanned = null;
        Outcome = outcome;
        State = state;
        ClosedAt = moment;
    }

    /// <summary>
    /// Writes down who turned; of an anonymous appeal nothing.
    /// </summary>
    /// <param name="applicant">The applicant.</param>
    private void Identify(AppealApplicant applicant)
    {
        ArgumentNullException.ThrowIfNull(applicant);
        if (IsAnonymous)
        {
            return;
        }

        ApplicantName = Guard.Text(applicant.Name, NameMaxLength, "ПІБ заявника");
        ApplicantKey = DocumentRegistration.KeyOf(ApplicantName);
        ApplicantAddress = Guard.OptionalText(applicant.Address, AddressMaxLength, "Адреса заявника");
        ApplicantPhone = Guard.OptionalText(applicant.Phone, PhoneMaxLength, "Телефон заявника");
        ApplicantEmail = Guard.OptionalText(applicant.Email, EmailMaxLength, "Електронна пошта заявника");
        SocialCategory = Guard.OptionalText(applicant.SocialCategory, CategoryMaxLength, "Соціальна категорія");
    }

    /// <summary>
    /// Refuses a change of an appeal nobody works on any more.
    /// </summary>
    private void EnsureOpen()
    {
        if (!IsOpen)
        {
            throw new DomainException(Texts.T("Роботу над зверненням уже завершено. Щоб змінити його, поверніть звернення до роботи."));
        }
    }

    /// <summary>
    /// Refuses to return a request for information: it is answered or refused.
    /// </summary>
    private void EnsureReturnable()
    {
        if (Kind == AppealKind.InformationRequest)
        {
            throw new DomainException(Texts.T("Запит на інформацію не повертають: на нього відповідають або відмовляють у встановлений строк."));
        }
    }

    /// <summary>
    /// Refuses an extension of a request the law gives none: an urgent one, a second one and one without a legal ground.
    /// </summary>
    /// <param name="extension">The extension.</param>
    private void EnsureExtendable(AppealExtension extension)
    {
        if (Kind != AppealKind.InformationRequest)
        {
            return;
        }

        if (IsUrgent)
        {
            throw new DomainException(Texts.T("Строк термінового запиту не продовжують: на нього відповідають протягом 48 годин."));
        }

        if (InformedOn is not null)
        {
            throw new DomainException(Texts.T("Строк цього запиту вже продовжено. Продовжити його можна лише один раз."));
        }

        if (extension.Ground is null)
        {
            throw new DomainException(Texts.T("Оберіть підставу продовження: великий обсяг інформації або пошук серед значної кількості даних."));
        }
    }

    /// <summary>
    /// Refuses to set an appeal aside for a reason that is not its own.
    /// </summary>
    /// <param name="decision">The decision.</param>
    private void EnsureReason(AppealSettingAside decision)
    {
        if (Kind == AppealKind.InformationRequest)
        {
            throw new DomainException(Texts.T("Запит на інформацію не можна залишити без розгляду: на нього відповідають або відмовляють у встановлений строк."));
        }

        if (decision.Reason == AppealSetAsideReason.Anonymous)
        {
            throw new DomainException(Texts.T("Анонімним звернення позначають лише під час реєстрації."));
        }

        if (decision.Reason == AppealSetAsideReason.LateComplaint && Kind != AppealKind.Complaint)
        {
            throw new DomainException(Texts.T("Через пропущений строк подання без розгляду можна залишити лише скаргу."));
        }

        if (decision is { Reason: AppealSetAsideReason.Repeated, PreviousAppealId: null })
        {
            throw new DomainException(Texts.T("Оберіть попереднє звернення, на яке вже дали відповідь."));
        }
    }

    /// <summary>
    /// Refuses to close an appeal while the document that answers it is not signed.
    /// </summary>
    private void EnsureNoAnswer()
    {
        if (AnswerDocumentId is not null)
        {
            throw new DomainException(Texts.T("Документ-відповідь ще не підписано. Дочекайтеся підпису або приберіть цей документ."));
        }
    }

    /// <summary>
    /// Refuses to add anything to an appeal whose applicant is erased.
    /// </summary>
    private void EnsureNotErased()
    {
        if (ErasedAt is not null)
        {
            throw new DomainException(Texts.T("Дані заявника вилучено, тому додати документ не можна."));
        }
    }

    /// <summary>
    /// The moment something that ends the work was done. The deadline of an urgent request is counted in hours, so its day
    /// alone would make an answer given in time a late one (review R9-E12).
    /// </summary>
    /// <param name="day">The day, checked already.</param>
    /// <param name="time">The Kyiv time; only an urgent request needs it.</param>
    /// <param name="moment">Now.</param>
    /// <returns>The moment.</returns>
    private DateTimeOffset MomentOf(DateOnly day, TimeOnly? time, DateTimeOffset moment)
    {
        if (!IsUrgent)
        {
            return EndOrNow(day, moment);
        }

        if (time is not { } clock)
        {
            throw new DomainException(Texts.T("Строк термінового запиту рахується в годинах, тому вкажіть і час."));
        }

        var at = AppealDeadlines.MomentOf(day, clock);
        if (at < ReceivedAt || at > moment)
        {
            throw new DomainException(Texts.T("Час має бути між надходженням запиту та поточною хвилиною."));
        }

        return at;
    }

    /// <summary>
    /// Refuses a day before the receipt or after today.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="moment">Now.</param>
    /// <param name="message">What the person is told.</param>
    private void CheckPast(DateOnly day, DateTimeOffset moment, string message)
    {
        if (day < ReceivedOn || day > DeadlineRules.DayOf(moment))
        {
            throw new DomainException(message);
        }
    }

    /// <summary>
    /// Counts a change and writes it into the timeline.
    /// </summary>
    /// <param name="kind">What was done.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="moment">When.</param>
    /// <param name="note">What they wrote.</param>
    /// <param name="day">The day it is about.</param>
    private void Touch(AppealActionKind kind, Guid? actorId, DateTimeOffset moment, string? note = null, DateOnly? day = null)
    {
        Revision++;
        Log(kind, actorId, moment, note, day);
    }

    /// <summary>
    /// Writes a line of the timeline.
    /// </summary>
    /// <param name="kind">What was done.</param>
    /// <param name="actorId">Who did it.</param>
    /// <param name="moment">When.</param>
    /// <param name="note">What they wrote.</param>
    /// <param name="day">The day it is about.</param>
    private void Log(AppealActionKind kind, Guid? actorId, DateTimeOffset moment, string? note = null, DateOnly? day = null)
        => _actions.Add(new AppealAction(Id, kind, actorId, moment, note, day));
}
