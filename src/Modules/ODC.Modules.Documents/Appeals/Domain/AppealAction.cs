using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// A line of the timeline of an appeal: who did what, and when.
/// </summary>
public sealed class AppealAction : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppealAction"/> class.
    /// </summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="kind">What was done.</param>
    /// <param name="actorId">Who did it, or <see langword="null"/> for the cabinet itself.</param>
    /// <param name="at">When.</param>
    /// <param name="note">What they wrote about it.</param>
    /// <param name="day">The day it is about (a new deadline, the day of an answer).</param>
    internal AppealAction(Guid appealId, AppealActionKind kind, Guid? actorId, DateTimeOffset at, string? note, DateOnly? day)
    {
        AppealId = appealId;
        Kind = kind;
        ActorId = actorId;
        At = at;
        Note = note;
        Day = day;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealAction"/> class for EF Core materialization.
    /// </summary>
    private AppealAction()
    {
    }

    /// <summary>
    /// Gets the appeal.
    /// </summary>
    public Guid AppealId { get; private set; }

    /// <summary>
    /// Gets what was done.
    /// </summary>
    public AppealActionKind Kind { get; private set; }

    /// <summary>
    /// Gets who did it; nobody for what the cabinet did by itself.
    /// </summary>
    public Guid? ActorId { get; private set; }

    /// <summary>
    /// Gets when it was done.
    /// </summary>
    public DateTimeOffset At { get; private set; }

    /// <summary>
    /// Gets what was written about it. It may tell of the applicant, so it is erased with their data.
    /// </summary>
    [AuditMask]
    public string? Note { get; private set; }

    /// <summary>
    /// Gets the day it is about: a new deadline, or the day of an answer.
    /// </summary>
    public DateOnly? Day { get; private set; }

    /// <summary>
    /// Erases what was written.
    /// </summary>
    internal void Erase() => Note = null;
}
