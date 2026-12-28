using ODC.Platform.Modules;

namespace ODC.Platform.Infrastructure.Persistence.Seeding;

/// <summary>
/// Which process warns of a protection the operator has not set (security review of 2026-12-28, R1, R9): each warning comes
/// from the process it is about, so that an authentication server, which takes no files and makes no backups, says nothing
/// of either, and a warning that is there means something is missing.
/// </summary>
public static class MissingProtections
{
    /// <summary>
    /// Whether this process warns that no backups are made by a schedule: they are the work of the process that does the
    /// background work.
    /// </summary>
    /// <param name="scheduled">Whether the backups are made by a schedule.</param>
    /// <param name="role">What this process does; null (no role registered) is a process that does everything.</param>
    /// <returns>True to warn.</returns>
    public static bool WarnsOfBackups(bool scheduled, IProcessRole? role)
        => !scheduled && role is not { RunsBackgroundWork: false };

    /// <summary>
    /// Whether this process warns that uploads are not scanned: only the process that serves the cabinet's requests takes
    /// files from people.
    /// </summary>
    /// <param name="configured">Whether a scanner is configured for this process.</param>
    /// <param name="role">What this process does; null (no role registered) is a process that does everything.</param>
    /// <returns>True to warn.</returns>
    public static bool WarnsOfScan(bool configured, IProcessRole? role)
        => !configured && role is not { ServesRequests: false };
}
