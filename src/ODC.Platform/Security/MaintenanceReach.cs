namespace ODC.Platform.Security;

/// <summary>
/// How far into a maintenance an address still answers (ADR 0011).
/// </summary>
public enum MaintenanceReach
{
    /// <summary>
    /// A change that still works while the cabinet is read-only, and is refused once it is closed: it changes nothing of
    /// the cabinet's content — a read sent as a POST, the live connection, a mark of what a person has read.
    /// </summary>
    ReadOnly,

    /// <summary>
    /// It answers during every maintenance: the health of the process, the client's page and files, the state of the
    /// maintenance and its administration, the sign-in.
    /// </summary>
    Always,
}
