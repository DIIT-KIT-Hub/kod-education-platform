namespace ODC.Platform.Shared.Domain.Maintenance;

/// <summary>
/// What a maintenance window closes once it began (ADR 0011).
/// </summary>
public enum MaintenanceMode
{
    /// <summary>
    /// Reading works, every change is refused.
    /// </summary>
    ReadOnly,

    /// <summary>
    /// Only the maintenance page, the sign-in and the health of the processes answer.
    /// </summary>
    Full,
}
