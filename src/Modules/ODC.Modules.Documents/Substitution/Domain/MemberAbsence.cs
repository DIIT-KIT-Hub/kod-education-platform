using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Substitution.Domain;

/// <summary>
/// The days a member of the organization is away, with the colleague who acts for them on the routes of documents
/// meanwhile. The substitute acts under their own name, and signs with their own key.
/// </summary>
public sealed class MemberAbsence : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Note"/>.
    /// </summary>
    public const int NoteMaxLength = 300;

    /// <summary>
    /// The longest absence in days, and how far ahead one may begin.
    /// </summary>
    public const int MaxDays = 366;

    /// <summary>
    /// How many present and future absences one person may have.
    /// </summary>
    public const int MaxPlanned = 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="MemberAbsence"/> class.
    /// </summary>
    /// <param name="memberId">Who is away.</param>
    /// <param name="substituteId">Who acts for them.</param>
    /// <param name="startsOn">The first day, in Kyiv time.</param>
    /// <param name="endsOn">The last day (it belongs to the absence).</param>
    /// <param name="note">What the person adds, if anything.</param>
    /// <param name="createdById">Who records it.</param>
    /// <param name="createdAt">When.</param>
    public MemberAbsence(Guid memberId, Guid substituteId, DateOnly startsOn, DateOnly endsOn, string? note, Guid createdById, DateTimeOffset createdAt)
    {
        if (memberId == substituteId)
        {
            throw new DomainException(Texts.T("Заступником може бути лише інша людина."));
        }

        if (endsOn < startsOn)
        {
            throw new DomainException(Texts.T("Останній день відсутності не може бути раніше за перший."));
        }

        if (endsOn.DayNumber - startsOn.DayNumber >= MaxDays)
        {
            throw new DomainException(Texts.T("Відсутність може тривати щонайбільше {0} днів.", MaxDays));
        }

        MemberId = memberId;
        SubstituteId = substituteId;
        StartsOn = startsOn;
        EndsOn = endsOn;
        Note = Guard.OptionalText(note, NoteMaxLength, "Примітка");
        CreatedById = createdById;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="MemberAbsence"/> class for EF Core materialization.
    /// </summary>
    private MemberAbsence()
    {
    }

    /// <summary>
    /// Gets who is away.
    /// </summary>
    public Guid MemberId { get; private set; }

    /// <summary>
    /// Gets who is away.
    /// </summary>
    public Member? Member { get; private set; }

    /// <summary>
    /// Gets who acts for them.
    /// </summary>
    public Guid SubstituteId { get; private set; }

    /// <summary>
    /// Gets who acts for them.
    /// </summary>
    public Member? Substitute { get; private set; }

    /// <summary>
    /// Gets the first day, in Kyiv time.
    /// </summary>
    public DateOnly StartsOn { get; private set; }

    /// <summary>
    /// Gets the last day, in Kyiv time.
    /// </summary>
    public DateOnly EndsOn { get; private set; }

    /// <summary>
    /// Gets what the person added. It may tell of their health: the trail keeps only that it changed.
    /// </summary>
    [AuditMask]
    public string? Note { get; private set; }

    /// <summary>
    /// Gets who recorded it: the person themselves or an administrator of the organization.
    /// </summary>
    public Guid CreatedById { get; private set; }

    /// <summary>
    /// Gets when it was recorded.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets when it was ended before its last day, or called off.
    /// </summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>
    /// Gets when the substitute was told of the documents that wait for the person.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? AnnouncedAt { get; private set; }

    /// <summary>
    /// Gets when the requests to the substitute were taken back after the absence.
    /// </summary>
    [AuditIgnore]
    public DateTimeOffset? SettledAt { get; private set; }

    /// <summary>
    /// Ends the absence now.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void End(DateTimeOffset moment) => EndedAt ??= moment;

    /// <summary>
    /// Erases the note: a person it is about was erased from the cabinet.
    /// </summary>
    internal void ForgetNote() => Note = null;

    /// <summary>
    /// Marks that the substitute was told.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void MarkAnnounced(DateTimeOffset moment) => AnnouncedAt = moment;

    /// <summary>
    /// Marks that the substitute is asked no more.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void MarkSettled(DateTimeOffset moment) => SettledAt = moment;
}
