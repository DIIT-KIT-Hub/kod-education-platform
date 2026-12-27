using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;

/// <summary>
/// The maintenance of the cabinet as whoever asks may know it.
/// </summary>
/// <param name="Now">The server's clock, for a countdown that does not trust the device's.</param>
/// <param name="Phase">Where the cabinet stands.</param>
/// <param name="Window">The announced or running window; nothing while the cabinet works as usual.</param>
/// <param name="CanManage">Whether the signed-in person manages the maintenance.</param>
/// <param name="Bypass">Whether this sign-in works in the cabinet during the maintenance.</param>
public sealed record MaintenanceStatusDto(
    DateTimeOffset Now,
    MaintenancePhase Phase,
    MaintenanceWindowNoticeDto? Window,
    bool CanManage,
    bool Bypass);
