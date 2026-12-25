using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// One taking of a resolution under control, or off it. The rows are only added: the control report tells by them who took a
/// resolution off, when and why.
/// </summary>
public sealed class ResolutionControlChange : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Reason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionControlChange"/> class.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="userId">Who decided it.</param>
    /// <param name="isControlled">Whether it is watched from then on.</param>
    /// <param name="reason">Why; required of taking it off.</param>
    /// <param name="changedAt">When.</param>
    internal ResolutionControlChange(Guid resolutionId, Guid userId, bool isControlled, string? reason, DateTimeOffset changedAt)
    {
        ResolutionId = resolutionId;
        UserId = userId;
        IsControlled = isControlled;
        Reason = isControlled
            ? Guard.OptionalText(reason, ReasonMaxLength, "Причина зняття з контролю")
            : Guard.Text(reason, ReasonMaxLength, "Причина зняття з контролю");
        ChangedAt = changedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionControlChange"/> class for EF Core materialization.
    /// </summary>
    private ResolutionControlChange()
    {
    }

    /// <summary>
    /// Gets the resolution.
    /// </summary>
    public Guid ResolutionId { get; private set; }

    /// <summary>
    /// Gets who decided it.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the profile of who decided it.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the resolution was watched from then on.
    /// </summary>
    public bool IsControlled { get; private set; }

    /// <summary>
    /// Gets why.
    /// </summary>
    [AuditMask]
    public string? Reason { get; private set; }

    /// <summary>
    /// Gets when.
    /// </summary>
    public DateTimeOffset ChangedAt { get; private set; }
}
