using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Deadlines.Domain;

/// <summary>
/// The mark that a participant was reminded of a deadline on a day. It is written in the save that queues the reminder and
/// is unique for the participant, the deadline and the day: of two servers that remind at once only one succeeds, and nobody
/// is reminded of the same deadline twice a day. A moved deadline begins its reminders anew.
/// </summary>
[AuditIgnore]
public sealed class DocumentDeadlineNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentDeadlineNotice"/> class.
    /// </summary>
    /// <param name="signerId">The step of the route.</param>
    /// <param name="dueAt">The deadline it is reminded of.</param>
    /// <param name="day">The Kyiv day of the reminder.</param>
    /// <param name="kind">What it says.</param>
    internal DocumentDeadlineNotice(Guid signerId, DateTimeOffset dueAt, DateOnly day, DeadlineNoticeKind kind)
    {
        SignerId = signerId;
        DueAt = dueAt;
        Day = day;
        Kind = kind;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentDeadlineNotice"/> class for EF Core materialization.
    /// </summary>
    private DocumentDeadlineNotice()
    {
    }

    /// <summary>
    /// Gets the step of the route.
    /// </summary>
    public Guid SignerId { get; private set; }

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
