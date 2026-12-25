using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// The part of one person in a resolution. It changes only through the <see cref="Domain.Resolution"/>.
/// </summary>
public sealed class ResolutionAssignee : Entity
{
    /// <summary>
    /// Maximum length of <see cref="ReportText"/>.
    /// </summary>
    public const int ReportMaxLength = 4000;

    /// <summary>
    /// Maximum length of <see cref="ReturnReason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// The documents the report names.
    /// </summary>
    private readonly List<ResolutionAnswer> _answers = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionAssignee"/> class.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="person">The person and what is asked of them.</param>
    /// <param name="dueOn">The last day of the resolution.</param>
    /// <param name="assignedAt">When they were assigned.</param>
    internal ResolutionAssignee(Guid resolutionId, ResolutionPerson person, DateOnly? dueOn, DateTimeOffset assignedAt)
    {
        ResolutionId = resolutionId;
        UserId = person.UserId;
        Part = person.Part;
        DueOn = dueOn;
        AssignedAt = assignedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionAssignee"/> class for EF Core materialization.
    /// </summary>
    private ResolutionAssignee()
    {
    }

    /// <summary>
    /// Gets the resolution.
    /// </summary>
    public Guid ResolutionId { get; private set; }

    /// <summary>
    /// Gets the resolution itself.
    /// </summary>
    public Resolution? Resolution { get; private set; }

    /// <summary>
    /// Gets the person.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the person's profile.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets what is asked of them.
    /// </summary>
    public ResolutionPart Part { get; private set; }

    /// <summary>
    /// Gets where their part stands.
    /// </summary>
    public ResolutionPartState State { get; private set; }

    /// <summary>
    /// Gets the last day of the resolution: a copy, so the list of one's assignments reads one index.
    /// </summary>
    public DateOnly? DueOn { get; private set; }

    /// <summary>
    /// Gets when they were assigned: from then on they read what happens around the document.
    /// </summary>
    public DateTimeOffset AssignedAt { get; private set; }

    /// <summary>
    /// Gets what they reported.
    /// </summary>
    [AuditMask]
    public string? ReportText { get; private set; }

    /// <summary>
    /// Gets when it was reported.
    /// </summary>
    public DateTimeOffset? ReportedAt { get; private set; }

    /// <summary>
    /// Gets who reported: the person, or their substitute while they were away.
    /// </summary>
    public Guid? ReportedById { get; private set; }

    /// <summary>
    /// Gets the profile of who reported.
    /// </summary>
    public Member? ReportedBy { get; private set; }

    /// <summary>
    /// Gets who accepted or returned the report last.
    /// </summary>
    public Guid? DecidedById { get; private set; }

    /// <summary>
    /// Gets the profile of who accepted or returned it.
    /// </summary>
    public Member? DecidedBy { get; private set; }

    /// <summary>
    /// Gets when it was accepted or returned last.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>
    /// Gets why the report was returned.
    /// </summary>
    [AuditMask]
    public string? ReturnReason { get; private set; }

    /// <summary>
    /// Gets the documents the report names.
    /// </summary>
    public IReadOnlyCollection<ResolutionAnswer> Answers => _answers;

    /// <summary>
    /// Gets a value indicating whether the resolution, while it is active, waits for a report of this person.
    /// </summary>
    public bool IsAwaited => Part != ResolutionPart.ForInformation && State is ResolutionPartState.Pending or ResolutionPartState.Returned;

    /// <summary>
    /// Takes the report.
    /// </summary>
    /// <param name="text">What was done.</param>
    /// <param name="answers">The documents it names.</param>
    /// <param name="actorId">Who reports.</param>
    /// <param name="moment">When.</param>
    internal void Report(string text, IReadOnlyCollection<Guid> answers, Guid actorId, DateTimeOffset moment)
    {
        ReportText = Guard.Text(text, ReportMaxLength, "Звіт про виконання");
        ReportedById = actorId;
        ReportedAt = moment;
        State = ResolutionPartState.Reported;
        ReturnReason = null;
        _answers.RemoveAll(a => !answers.Contains(a.DocumentId));
        _answers.AddRange(answers.Where(id => !_answers.Exists(a => a.DocumentId == id)).Distinct().ToList().ConvertAll(id => new ResolutionAnswer(Id, id)));
    }

    /// <summary>
    /// Accepts the report.
    /// </summary>
    /// <param name="actorId">Who accepts it.</param>
    /// <param name="moment">When.</param>
    internal void Accept(Guid actorId, DateTimeOffset moment)
    {
        DecidedById = actorId;
        DecidedAt = moment;
        State = ResolutionPartState.Accepted;
    }

    /// <summary>
    /// Returns the report: the part waits for the person again.
    /// </summary>
    /// <param name="reason">What is missing.</param>
    /// <param name="actorId">Who returns it.</param>
    /// <param name="moment">When.</param>
    internal void Return(string reason, Guid actorId, DateTimeOffset moment)
    {
        ReturnReason = Guard.Text(reason, ReasonMaxLength, "Причина повернення");
        DecidedById = actorId;
        DecidedAt = moment;
        State = ResolutionPartState.Returned;
    }

    /// <summary>
    /// Asks something else of the person.
    /// </summary>
    /// <param name="part">What is asked now.</param>
    internal void Ask(ResolutionPart part) => Part = part;

    /// <summary>
    /// Follows the last day of the resolution.
    /// </summary>
    /// <param name="dueOn">The day.</param>
    internal void MoveDue(DateOnly? dueOn) => DueOn = dueOn;

    /// <summary>
    /// Gives the part to the person: their resolution was a draft until now.
    /// </summary>
    /// <param name="moment">When.</param>
    internal void Begin(DateTimeOffset moment) => AssignedAt = moment;

    /// <summary>
    /// Forgets why the report was returned: the person was erased.
    /// </summary>
    internal void ForgetReason() => ReturnReason = null;
}
