using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// The mark that a person was reminded of the last day of a resolution on a day, written in the save that queues the
/// reminder: of two servers that remind at once only one succeeds, and nobody is reminded twice a day.
/// </summary>
[AuditIgnore]
public sealed class ResolutionNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionNotice"/> class.
    /// </summary>
    /// <param name="assigneeId">The part of the resolution.</param>
    /// <param name="dueOn">The last day it is reminded of.</param>
    /// <param name="day">The Kyiv day of the reminder.</param>
    /// <param name="kind">What it says.</param>
    internal ResolutionNotice(Guid assigneeId, DateOnly dueOn, DateOnly day, DeadlineNoticeKind kind)
    {
        AssigneeId = assigneeId;
        DueOn = dueOn;
        Day = day;
        Kind = kind;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionNotice"/> class for EF Core materialization.
    /// </summary>
    private ResolutionNotice()
    {
    }

    /// <summary>
    /// Gets the part of the resolution.
    /// </summary>
    public Guid AssigneeId { get; private set; }

    /// <summary>
    /// Gets the last day the reminder was about.
    /// </summary>
    public DateOnly DueOn { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the reminder.
    /// </summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// Gets what the reminder said.
    /// </summary>
    public DeadlineNoticeKind Kind { get; private set; }
}
