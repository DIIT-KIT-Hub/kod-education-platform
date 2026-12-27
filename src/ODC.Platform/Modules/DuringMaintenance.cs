namespace ODC.Platform.Modules;

/// <summary>
/// What a background service does while the cabinet is read-only or closed for maintenance (ADR 0011): each one says it
/// when it is registered (<see cref="BackgroundWork"/>), as it names its place.
/// </summary>
public enum DuringMaintenance
{
    /// <summary>
    /// It goes on: it finishes what was already saved (the outbox, the e-mail queue, the members' copies), or keeps the
    /// process and its security healthy (keys, connections, checkpoints of the audit trail, backups).
    /// </summary>
    Continues,

    /// <summary>
    /// It waits for the end (<c>MaintenancePause</c>): routine work that changes the cabinet's content, reminds people of
    /// work they cannot do now, or loads the storage — reminders, digests, upkeep, indexing, retention, clean-up.
    /// </summary>
    Pauses,
}
