namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// What happened to a maintenance, as the platform's administrators are told of it (<see cref="MaintenanceEmails"/>).
/// </summary>
internal enum MaintenanceStep
{
    /// <summary>
    /// It was planned for later.
    /// </summary>
    Scheduled,

    /// <summary>
    /// It was begun at once.
    /// </summary>
    Started,

    /// <summary>
    /// Its plan changed.
    /// </summary>
    Changed,

    /// <summary>
    /// It was ended.
    /// </summary>
    Ended,

    /// <summary>
    /// It was cancelled before its start.
    /// </summary>
    Cancelled,
}
