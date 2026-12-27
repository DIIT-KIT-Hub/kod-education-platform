using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// The mark that a deadline of an appeal was reminded of on a day, written in the save that queues the reminder: of two
/// servers that remind at once only one succeeds.
/// </summary>
[AuditIgnore]
public sealed class AppealNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AppealNotice"/> class.
    /// </summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="subject">Which of its deadlines it is reminded of.</param>
    /// <param name="dueOn">That deadline.</param>
    /// <param name="day">The Kyiv day of the reminder.</param>
    /// <param name="kind">What it says.</param>
    internal AppealNotice(Guid appealId, AppealDueSubject subject, DateOnly dueOn, DateOnly day, DeadlineNoticeKind kind)
    {
        AppealId = appealId;
        Subject = subject;
        DueOn = dueOn;
        Day = day;
        Kind = kind;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AppealNotice"/> class for EF Core materialization.
    /// </summary>
    private AppealNotice()
    {
    }

    /// <summary>
    /// Gets the appeal.
    /// </summary>
    public Guid AppealId { get; private set; }

    /// <summary>
    /// Gets which of the deadlines of the appeal the reminder was about: two of them may come on one day.
    /// </summary>
    public AppealDueSubject Subject { get; private set; }

    /// <summary>
    /// Gets the deadline the reminder was about.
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
