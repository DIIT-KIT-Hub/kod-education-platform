using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// One moving of the last day of a resolution. The rows are only added.
/// </summary>
public sealed class ResolutionDueChange : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Reason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionDueChange"/> class.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="userId">Who moved the day.</param>
    /// <param name="previousDueOn">The former day, if there was one.</param>
    /// <param name="dueOn">The new day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="changedAt">When.</param>
    internal ResolutionDueChange(Guid resolutionId, Guid userId, DateOnly? previousDueOn, DateOnly dueOn, string reason, DateTimeOffset changedAt)
    {
        ResolutionId = resolutionId;
        UserId = userId;
        PreviousDueOn = previousDueOn;
        DueOn = dueOn;
        Reason = Guard.Text(reason, ReasonMaxLength, "Причина перенесення строку");
        ChangedAt = changedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionDueChange"/> class for EF Core materialization.
    /// </summary>
    private ResolutionDueChange()
    {
        Reason = string.Empty;
    }

    /// <summary>
    /// Gets the resolution.
    /// </summary>
    public Guid ResolutionId { get; private set; }

    /// <summary>
    /// Gets who moved the day.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the profile of who moved it.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the former day (<see langword="null"/> when there was none).
    /// </summary>
    public DateOnly? PreviousDueOn { get; private set; }

    /// <summary>
    /// Gets the new day.
    /// </summary>
    public DateOnly DueOn { get; private set; }

    /// <summary>
    /// Gets why it was moved.
    /// </summary>
    [AuditMask]
    public string Reason { get; private set; }

    /// <summary>
    /// Gets when it was moved.
    /// </summary>
    public DateTimeOffset ChangedAt { get; private set; }
}
