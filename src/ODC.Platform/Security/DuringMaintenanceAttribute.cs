namespace ODC.Platform.Security;

/// <summary>
/// Marks an address that answers during a maintenance of the cabinet though the gate would refuse it (ADR 0011): a change
/// while the cabinet is read-only (<see cref="MaintenanceReach.ReadOnly"/>), or anything while it is closed
/// (<see cref="MaintenanceReach.Always"/>). Without the mark a safe request (GET, HEAD, OPTIONS) works while the cabinet
/// is read-only and nothing works while it is closed. Every mark says why, and <c>MaintenanceSurfaceTests</c> holds the
/// list: a new one is a decision.
/// </summary>
/// <param name="reach">How far into a maintenance the address answers.</param>
/// <param name="reason">Why it may.</param>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class DuringMaintenanceAttribute(MaintenanceReach reach, string reason) : Attribute
{
    /// <summary>
    /// Gets how far into a maintenance the address answers.
    /// </summary>
    public MaintenanceReach Reach { get; } = reach;

    /// <summary>
    /// Gets why it may.
    /// </summary>
    public string Reason { get; } = reason;
}
