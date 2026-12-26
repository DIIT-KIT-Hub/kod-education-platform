using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.External.Domain;

/// <summary>
/// The mark that an invited person was reminded of a deadline on a day. It is written in the save that queues the reminder and is
/// unique for the person and the day: of two servers that remind at once only one succeeds, and nobody gets two letters a day, not
/// even about a deadline moved in between.
/// </summary>
[AuditIgnore]
public sealed class ExternalDeadlineNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalDeadlineNotice"/> class.
    /// </summary>
    /// <param name="invitedSignerId">The person's place on the route.</param>
    /// <param name="dueAt">The deadline it is reminded of.</param>
    /// <param name="day">The Kyiv day of the reminder.</param>
    /// <param name="kind">What it says.</param>
    internal ExternalDeadlineNotice(Guid invitedSignerId, DateTimeOffset dueAt, DateOnly day, DeadlineNoticeKind kind)
    {
        InvitedSignerId = invitedSignerId;
        DueAt = dueAt;
        Day = day;
        Kind = kind;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalDeadlineNotice"/> class for EF Core materialization.
    /// </summary>
    private ExternalDeadlineNotice()
    {
    }

    /// <summary>
    /// Gets the person's place on the route.
    /// </summary>
    public Guid InvitedSignerId { get; private set; }

    /// <summary>
    /// Gets the deadline the reminder was about.
    /// </summary>
    public DateTimeOffset DueAt { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the reminder.
    /// </summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// Gets what the reminder said.
    /// </summary>
    public DeadlineNoticeKind Kind { get; private set; }
}
