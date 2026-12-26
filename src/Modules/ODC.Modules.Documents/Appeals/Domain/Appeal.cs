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
        State = AppealState.Registered;
        Revision = 1;
        Log(AppealActionKind.Registered, registrarId, moment);
        if (IsAnonymous)
        {
            State = AppealState.NotConsidered;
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
    /// Gets the body it was sent on to.
    /// </summary>
    public string? RedirectedTo { get; private set; }

    /// <summary>
    /// Gets the day it was sent on.
    /// </summary>
    public DateOnly? RedirectedOn { get; private set; }

    /// <summary>
    /// Gets the document that answers it.
    /// </summary>
    public Guid? AnswerDocumentId { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the answer.
    /// </summary>
    public DateOnly? AnsweredOn { get; private set; }

    /// <summary>
    /// Gets when the organization did what it owed: the answer was signed or given, or the appeal was sent on. Compared with
    /// <see cref="DueAt"/> it tells whether that was in time.
    /// </summary>
    public DateTimeOffset? FulfilledAt { get; private set; }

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
    /// Extends the deadline. The applicant is told of it, and an appeal that is late already is not extended.
    /// </summary>
    /// <param name="day">The new last day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="informedOn">The day the applicant was told.</param>
    /// <param name="calendar">The working days.</param>
    /// <param name="actorId">Who extends it.</param>
    /// <param name="moment">When.</param>
    internal void Extend(DateOnly day, string reason, DateOnly informedOn, WorkCalendar calendar, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        if (IsOverdue(moment))
        {
            throw new DomainException(Texts.T("Строк уже минув, тому продовжити його не можна."));
        }

        var latest = AppealDeadlines.LongestOf(Kind, ReceivedOn, RegisteredOn, calendar);
        if (day <= DueOn || day > latest)
        {
            throw new DomainException(DueOn < latest
                ? Texts.T("Новий строк має бути від {0} до {1}.", Shown(DueOn.AddDays(1)), Shown(latest))
                : Texts.T("Строк уже найдовший з можливих, тому продовжити його не можна."));
        }

        var why = Guard.Text(reason, NoteMaxLength, "Причина продовження");
        CheckPast(informedOn, moment, Texts.T("День, коли повідомили заявника, має бути між надходженням звернення та сьогодні."));
        var deadline = AppealDeadlines.EndOf(day);
        DueOn = deadline.Day;
        DueAt = deadline.At;
        InformedOn = informedOn;
        State = AppealState.Extended;
        Touch(AppealActionKind.Extended, actorId, moment, why, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Sends it on to the body it belongs to, which closes it here.
    /// </summary>
    /// <param name="addressee">The body.</param>
    /// <param name="day">The day it was sent on.</param>
    /// <param name="note">What else is worth knowing.</param>
    /// <param name="calendar">The working days.</param>
    /// <param name="actorId">Who sends it on.</param>
    /// <param name="moment">When it is recorded.</param>
    internal void Redirect(string addressee, DateOnly day, string? note, WorkCalendar calendar, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
        EnsureNoAnswer();
        CheckPast(day, moment, Texts.T("День пересилання має бути між надходженням звернення та сьогодні."));
        var last = AppealDeadlines.RedirectBy(Kind, ReceivedOn, calendar);
        if (day > last)
        {
            throw new DomainException(Texts.T("Переслати звернення можна було до {0}. Дайте заявнику відповідь і закрийте звернення з підсумком.", Shown(last)));
        }

        var body = Guard.Text(addressee, BodyMaxLength, "Кому переслано");
        var text = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        RedirectedTo = body;
        RedirectedOn = day;
        FulfilledAt = EndOrNow(day, moment);
        Outcome = AppealOutcome.Redirected;
        State = AppealState.Redirected;
        ClosedAt = moment;
        Touch(AppealActionKind.Redirected, actorId, moment, text, day);
        Raise(new AppealProgressed(Id, actorId, AppealStep.Changed));
    }

    /// <summary>
    /// Names the document that answers it. One that is signed already answers it at once; another one as soon as it is.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="completedAt">When its route was completed.</param>
    /// <param name="actorId">Who names it.</param>
    /// <param name="moment">When.</param>
    internal void LinkAnswer(Guid documentId, DateTimeOffset? completedAt, Guid actorId, DateTimeOffset moment)
    {
        EnsureOpen();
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
    internal void Close(AppealOutcome outcome, DateOnly? answeredOn, string? note, Guid actorId, DateTimeOffset moment)
    {
        var text = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        if (State != AppealState.Answered)
        {
            EnsureOpen();
            EnsureNoAnswer();
            if (answeredOn is not { } day || text is null)
            {
                throw new DomainException(Texts.T("Щоб закрити звернення без документа-відповіді, вкажіть день відповіді та як її надали."));
            }

            CheckPast(day, moment, Texts.T("День відповіді має бути між надходженням звернення та сьогодні."));
            AnsweredOn = day;
            FulfilledAt = EndOrNow(day, moment);
        }

        Outcome = outcome;
        State = AppealState.Closed;
        ClosedAt = moment;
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
        if (IsOpen || State == AppealState.NotConsidered)
        {
            throw new DomainException(Texts.T("Повернути до роботи можна лише закрите, переслане звернення або звернення з відповіддю."));
        }

        if (ErasedAt is not null)
        {
            throw new DomainException(Texts.T("Дані заявника вилучено, тому повернути звернення до роботи не можна."));
        }

        var why = Guard.Text(reason, NoteMaxLength, "Причина повернення");
        AnswerDocumentId = null;
        AnsweredOn = null;
        FulfilledAt = null;
        RedirectedTo = null;
        RedirectedOn = null;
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
