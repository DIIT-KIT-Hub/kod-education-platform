using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// What everybody may know of the cabinet's maintenance at a moment: the answer of <c>GET /api/v1/maintenance</c> begins
/// with it, and a refusal of the gate carries it in the member <c>maintenance</c> of its problem details, so a page learns
/// the state from whichever answer comes first (ADR 0011). Nothing here tells why the maintenance is made, who planned it
/// or what a window says before it is announced.
/// </summary>
/// <param name="Now">The server's clock, for a countdown that does not trust the device's.</param>
/// <param name="Phase">Where the cabinet stands.</param>
/// <param name="Window">The announced or running window; nothing while the cabinet works as usual.</param>
public sealed record MaintenanceNoticeDto(DateTimeOffset Now, MaintenancePhase Phase, MaintenanceWindowNoticeDto? Window)
{
    /// <summary>
    /// Describes what a snapshot says at a moment.
    /// </summary>
    /// <param name="snapshot">The maintenance as the process knows it.</param>
    /// <param name="now">The moment.</param>
    /// <param name="english">Whether the reader's language is English.</param>
    /// <returns>The notice.</returns>
    public static MaintenanceNoticeDto From(MaintenanceSnapshot snapshot, DateTimeOffset now, bool english)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var phase = snapshot.PhaseAt(now);
        return phase == MaintenancePhase.None || snapshot.WindowId is not { } id
            ? new MaintenanceNoticeDto(now, MaintenancePhase.None, null)
            : new MaintenanceNoticeDto(
                now,
                phase,
                new MaintenanceWindowNoticeDto(
                    id,
                    snapshot.Mode,
                    snapshot.StartsAt,
                    snapshot.EndsAt,
                    snapshot.EndsAutomatically,
                    snapshot.IsOverrunAt(now),
                    snapshot.MessageIn(english)));
    }
}
