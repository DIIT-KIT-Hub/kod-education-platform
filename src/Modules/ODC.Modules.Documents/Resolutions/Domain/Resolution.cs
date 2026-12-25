using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// A resolution on a document: what its author asks people of the organization to do about it, and by when. The person
/// responsible may hand parts of it on (a resolution under it). Every change moves <see cref="Revision"/>, so the row
/// version of the resolution covers its people too: two changes at once never both win.
/// </summary>
public sealed class Resolution : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Text"/>.
    /// </summary>
    public const int TextMaxLength = 2000;

    /// <summary>
    /// Maximum length of <see cref="CancelReason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// The most people of one resolution.
    /// </summary>
    public const int MaxAssignees = 20;

    /// <summary>
    /// How deep resolutions stand under one another (the first one is 1).
    /// </summary>
    public const int MaxDepth = 5;

    /// <summary>
    /// The most resolutions of one document.
    /// </summary>
    public const int MaxPerDocument = 100;

    /// <summary>
    /// The people.
    /// </summary>
    private readonly List<ResolutionAssignee> _assignees = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Resolution"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="parent">The resolution whose responsible person hands a part of it on, or <see langword="null"/>.</param>
    /// <param name="authorId">Who writes it.</param>
    /// <param name="text">What is asked.</param>
    /// <param name="dueOn">The last day, in Kyiv time; one under another resolution without a day of its own takes that one's.</param>
    /// <param name="isControlled">Whether its execution is watched.</param>
    /// <param name="people">Who carries it out.</param>
    /// <param name="moment">When it is written.</param>
    internal Resolution(Guid documentId, Resolution? parent, Guid authorId, string text, DateOnly? dueOn, bool isControlled, IReadOnlyCollection<ResolutionPerson> people, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(people);
        CheckPeople(people, authorId);
        Depth = 1;
        if (parent is not null)
        {
            parent.EnsureActive();
            if (parent.Depth >= MaxDepth)
            {
                throw new DomainException(Texts.T("Доручення можна передавати далі щонайбільше {0} разів.", MaxDepth - 1));
            }

            ParentId = parent.Id;
            Depth = parent.Depth + 1;
            dueOn ??= parent.DueOn;
            parent.Touch();
        }

        CheckDay(dueOn, DeadlineRules.DayOf(moment), parent?.DueOn);
        DocumentId = documentId;
        AuthorId = authorId;
        Text = Guard.Text(text, TextMaxLength, "Текст доручення");
        DueOn = dueOn;
        IsControlled = isControlled;
        Revision = 1;
        _assignees.AddRange(people.Select(p => new ResolutionAssignee(Id, p, dueOn, moment)));
        Tell(authorId, ResolutionStep.Assigned, [.. people.Select(static p => p.UserId)]);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Resolution"/> class for EF Core materialization.
    /// </summary>
    private Resolution()
    {
        Text = string.Empty;
    }

    /// <summary>
    /// Gets the document (the main one of a package).
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the resolution this one stands under.
    /// </summary>
    public Guid? ParentId { get; private set; }

    /// <summary>
    /// Gets how deep it stands: 1 for one written on the document itself.
    /// </summary>
    public int Depth { get; private set; }

    /// <summary>
    /// Gets who wrote it.
    /// </summary>
    public Guid AuthorId { get; private set; }

    /// <summary>
    /// Gets the profile of who wrote it.
    /// </summary>
    public Member? Author { get; private set; }

    /// <summary>
    /// Gets what is asked.
    /// </summary>
    [AuditMask]
    public string Text { get; private set; }

    /// <summary>
    /// Gets the last day, in Kyiv time.
    /// </summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>
    /// Gets a value indicating whether its execution is watched: it stands on the control board, and its author is told
    /// once it is overdue.
    /// </summary>
    public bool IsControlled { get; private set; }

    /// <summary>
    /// Gets where it stands.
    /// </summary>
    public ResolutionState State { get; private set; }

    /// <summary>
    /// Gets the Kyiv day the responsible person reported on; <see langword="null"/> until they do and once the report is
    /// returned. It, not the acceptance, tells whether the resolution was carried out in time.
    /// </summary>
    public DateOnly? ExecutedOn { get; private set; }

    /// <summary>
    /// Gets when it was completed or cancelled.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets who completed or cancelled it.
    /// </summary>
    public Guid? ClosedById { get; private set; }

    /// <summary>
    /// Gets why it was cancelled, if that was said.
    /// </summary>
    [AuditMask]
    public string? CancelReason { get; private set; }

    /// <summary>
    /// Gets the number of its changes: what a person decides about it names the one they were shown.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Gets the people.
    /// </summary>
    public IReadOnlyCollection<ResolutionAssignee> Assignees => _assignees;

    /// <summary>
    /// Gets the person who answers for it.
    /// </summary>
    public ResolutionAssignee Responsible => _assignees.Find(static a => a.Part == ResolutionPart.Responsible)
        ?? throw new InvalidOperationException("The people of the resolution are not loaded.");

    /// <summary>
    /// Takes a report.
    /// </summary>
    /// <param name="assignee">Whose part it is about.</param>
    /// <param name="text">What was done.</param>
    /// <param name="answers">The documents it names.</param>
    /// <param name="actorId">Who reports: the person or their substitute.</param>
    /// <param name="moment">When.</param>
    internal void Report(ResolutionAssignee assignee, string text, IReadOnlyCollection<Guid> answers, Guid actorId, DateTimeOffset moment)
    {
        EnsureActive();
        if (!assignee.IsAwaited)
        {
            throw new DomainException(Texts.T("Від цієї людини зараз не очікують звіту."));
        }

        if (answers.Count > ResolutionAnswer.MaxPerReport)
        {
            throw new DomainException(Texts.T("До звіту можна додати щонайбільше {0} документів.", ResolutionAnswer.MaxPerReport));
        }

        assignee.Report(text, answers, actorId, moment);
        if (assignee.Part == ResolutionPart.Responsible)
        {
            ExecutedOn = DeadlineRules.DayOf(moment);
        }

        Touch();
        Tell(actorId, ResolutionStep.Reported, [assignee.UserId]);
    }

    /// <summary>
    /// Accepts a report. That of the responsible person completes the resolution: nothing more is asked of anybody.
    /// </summary>
    /// <param name="assignee">Whose report.</param>
    /// <param name="actorId">Who accepts it.</param>
    /// <param name="moment">When.</param>
    internal void Accept(ResolutionAssignee assignee, Guid actorId, DateTimeOffset moment)
    {
        EnsureReported(assignee);
        assignee.Accept(actorId, moment);
        Touch();
        if (assignee.Part != ResolutionPart.Responsible)
        {
            Tell(actorId, ResolutionStep.Accepted, [assignee.UserId]);
            return;
        }

        Close(ResolutionState.Done, actorId, moment);
        Tell(actorId, ResolutionStep.Done, [.. _assignees.Where(static a => a.Part != ResolutionPart.ForInformation).Select(static a => a.UserId)]);
    }

    /// <summary>
    /// Returns a report: its part waits for the person again.
    /// </summary>
    /// <param name="assignee">Whose report.</param>
    /// <param name="reason">What is missing.</param>
    /// <param name="actorId">Who returns it.</param>
    /// <param name="moment">When.</param>
    internal void Return(ResolutionAssignee assignee, string reason, Guid actorId, DateTimeOffset moment)
    {
        EnsureReported(assignee);
        assignee.Return(reason, actorId, moment);
        if (assignee.Part == ResolutionPart.Responsible)
        {
            ExecutedOn = null;
        }

        Touch();
        Tell(actorId, ResolutionStep.Returned, [assignee.UserId]);
    }

    /// <summary>
    /// Calls the resolution off.
    /// </summary>
    /// <param name="reason">Why, if that is said.</param>
    /// <param name="actorId">Who cancels it.</param>
    /// <param name="moment">When.</param>
    internal void Cancel(string? reason, Guid actorId, DateTimeOffset moment)
    {
        EnsureActive();
        CancelReason = Guard.OptionalText(reason, ReasonMaxLength, "Причина скасування");
        Close(ResolutionState.Cancelled, actorId, moment);
        Touch();
        Tell(actorId, ResolutionStep.Cancelled, [.. _assignees.Select(static a => a.UserId)]);
    }

    /// <summary>
    /// Moves the last day.
    /// </summary>
    /// <param name="day">The new day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actorId">Who moves it.</param>
    /// <param name="moment">When.</param>
    /// <param name="parent">The resolution it stands under.</param>
    /// <param name="latestBelow">The latest day of the active resolutions under it.</param>
    /// <returns>The change to keep.</returns>
    internal ResolutionDueChange MoveDue(DateOnly day, string reason, Guid actorId, DateTimeOffset moment, Resolution? parent, DateOnly? latestBelow)
    {
        EnsureActive();
        if (day == DueOn)
        {
            throw new DomainException(Texts.T("Доручення вже має такий строк. Оберіть інший день."));
        }

        CheckDay(day, DeadlineRules.DayOf(moment), parent?.DueOn);
        if (latestBelow is { } latest && latest > day)
        {
            throw new DomainException(Texts.T("Строк не може бути раніше за строк переданих доручень: {0}.", latest.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)));
        }

        var change = new ResolutionDueChange(Id, actorId, DueOn, day, reason, moment);
        DueOn = day;
        _assignees.ForEach(a => a.MoveDue(day));
        parent?.Touch();
        Touch();
        Raise(new ResolutionProgressed(Id, actorId, ResolutionStep.DueMoved, [.. _assignees.Select(static a => a.UserId)], change.Id));
        return change;
    }

    /// <summary>
    /// Takes the resolution under control, or off it.
    /// </summary>
    /// <param name="isControlled">Whether it is watched from now on.</param>
    /// <returns>Whether anything changed.</returns>
    internal bool SetControl(bool isControlled)
    {
        EnsureActive();
        if (IsControlled == isControlled)
        {
            return false;
        }

        IsControlled = isControlled;
        Touch();
        return true;
    }

    /// <summary>
    /// Changes who carries it out. Whoever stays keeps their part as it is; a person who reported already is neither
    /// taken off nor asked for something else, since their report would lose its place.
    /// </summary>
    /// <param name="people">The people from now on.</param>
    /// <param name="actorId">Who changes them.</param>
    /// <param name="moment">When.</param>
    /// <param name="hasOpenBelow">Whether the responsible person handed a part on that is still open.</param>
    /// <returns>Whom the resolution asks nothing of any more.</returns>
    internal IReadOnlyList<Guid> SetPeople(IReadOnlyCollection<ResolutionPerson> people, Guid actorId, DateTimeOffset moment, bool hasOpenBelow)
    {
        EnsureActive();
        CheckPeople(people, AuthorId);
        var wanted = people.ToDictionary(static p => p.UserId, static p => p.Part);
        var changed = _assignees.FindAll(a => !wanted.TryGetValue(a.UserId, out var part) || part != a.Part);
        if (changed.Exists(static a => a.State is ResolutionPartState.Reported or ResolutionPartState.Accepted))
        {
            throw new DomainException(Texts.T("Людину, яка вже відзвітувала, не можна прибрати або змінити її роль."));
        }

        if (hasOpenBelow && changed.Contains(Responsible))
        {
            throw new DomainException(Texts.T("Відповідальну людину не можна змінити, поки не завершено доручення, які вона передала."));
        }

        List<Guid> removed = [.. changed.Where(a => !wanted.ContainsKey(a.UserId)).Select(static a => a.UserId)];
        _assignees.RemoveAll(a => removed.Contains(a.UserId));
        foreach (var assignee in _assignees)
        {
            assignee.Ask(wanted[assignee.UserId]);
        }

        var added = people.Where(p => !_assignees.Exists(a => a.UserId == p.UserId)).ToList();
        _assignees.AddRange(added.Select(p => new ResolutionAssignee(Id, p, DueOn, moment)));
        Touch();
        Tell(actorId, ResolutionStep.PeopleChanged, added.ConvertAll(static p => p.UserId));
        return removed;
    }

    /// <summary>
    /// Refuses people a resolution cannot have.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="authorId">The author, who gives nothing to themselves.</param>
    private static void CheckPeople(IReadOnlyCollection<ResolutionPerson> people, Guid authorId)
    {
        if (people.Count > MaxAssignees)
        {
            throw new DomainException(Texts.T("У дорученні може бути щонайбільше {0} людей.", MaxAssignees));
        }

        if (people.Count(static p => p.Part == ResolutionPart.Responsible) != 1)
        {
            throw new DomainException(Texts.T("Оберіть одну відповідальну людину."));
        }

        if (people.Select(static p => p.UserId).Distinct().Count() != people.Count)
        {
            throw new DomainException(Texts.T("Кожну людину можна додати до доручення лише один раз."));
        }

        if (people.Any(p => p.UserId == authorId))
        {
            throw new DomainException(Texts.T("Автор доручення не може бути його виконавцем."));
        }
    }

    /// <summary>
    /// Refuses a last day that is over, too far or after that of the resolution above.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="today">Today, in Kyiv time.</param>
    /// <param name="latest">The last day of the resolution above, if it has one.</param>
    private static void CheckDay(DateOnly? day, DateOnly today, DateOnly? latest)
    {
        if (day is not { } chosen)
        {
            return;
        }

        if (latest is { } last && chosen > last)
        {
            throw new DomainException(Texts.T("Строк не може бути пізніше за строк основного доручення: {0}.", last.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)));
        }

        // A part handed on after the last day of the resolution above takes that day, though it is over.
        if ((chosen < today && chosen != latest) || chosen > today.AddDays(DeadlineRules.MaxDays))
        {
            throw new DomainException(Texts.T("Оберіть строк від сьогодні, щонайбільше на рік уперед."));
        }
    }

    /// <summary>
    /// Refuses a change of a closed resolution.
    /// </summary>
    private void EnsureActive()
    {
        if (State != ResolutionState.Active)
        {
            throw new DomainException(Texts.T("Доручення вже закрито."));
        }
    }

    /// <summary>
    /// Refuses a decision about a report that was not given.
    /// </summary>
    /// <param name="assignee">The part.</param>
    private void EnsureReported(ResolutionAssignee assignee)
    {
        EnsureActive();
        if (assignee.State != ResolutionPartState.Reported)
        {
            throw new DomainException(Texts.T("Звіту, який можна прийняти або повернути, немає."));
        }
    }

    /// <summary>
    /// Closes the resolution.
    /// </summary>
    /// <param name="state">How.</param>
    /// <param name="actorId">Who closes it.</param>
    /// <param name="moment">When.</param>
    private void Close(ResolutionState state, Guid actorId, DateTimeOffset moment)
    {
        State = state;
        ClosedAt = moment;
        ClosedById = actorId;
    }

    /// <summary>
    /// Moves the revision on.
    /// </summary>
    private void Touch() => Revision++;

    /// <summary>
    /// Tells the other modules what happened.
    /// </summary>
    /// <param name="actorId">Who did it.</param>
    /// <param name="step">What.</param>
    /// <param name="people">The people it concerns.</param>
    private void Tell(Guid actorId, ResolutionStep step, IReadOnlyList<Guid> people) => Raise(new ResolutionProgressed(Id, actorId, step, people));
}
