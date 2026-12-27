namespace ODC.Platform.Shared.Domain.Maintenance;

/// <summary>
/// How a maintenance window ended.
/// </summary>
public enum MaintenanceOutcome
{
    /// <summary>
    /// It began and was ended: by a person, by the operator or, when it ends as planned, by the clock.
    /// </summary>
    Completed,

    /// <summary>
    /// It was called off before it began.
    /// </summary>
    Cancelled,
}
