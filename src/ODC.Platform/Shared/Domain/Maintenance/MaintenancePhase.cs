namespace ODC.Platform.Shared.Domain.Maintenance;

/// <summary>
/// Where the cabinet stands at a moment: worked out from the open window and the clock, never stored, so every process
/// answers the same without being told that a planned start has come (ADR 0011).
/// </summary>
public enum MaintenancePhase
{
    /// <summary>
    /// The cabinet works as usual: no window is open, or the open one is not announced yet.
    /// </summary>
    None,

    /// <summary>
    /// A window is announced and has not begun: the pages show when it will.
    /// </summary>
    Announced,

    /// <summary>
    /// The window began in the mode <see cref="MaintenanceMode.ReadOnly"/>.
    /// </summary>
    ReadOnly,

    /// <summary>
    /// The window began in the mode <see cref="MaintenanceMode.Full"/>.
    /// </summary>
    Full,
}
