using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;

/// <summary>
/// A maintenance as an administrator sees it.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Mode">What it closes.</param>
/// <param name="StartsAt">The planned start.</param>
/// <param name="EndsAt">The planned end.</param>
/// <param name="AnnouncedFrom">Since when the pages tell of it.</param>
/// <param name="EndsAutomatically">Whether it ends by itself at the planned end.</param>
/// <param name="MessageUk">What the people are told, in Ukrainian.</param>
/// <param name="MessageEn">The same in English.</param>
/// <param name="CreatedAt">When it was planned.</param>
/// <param name="CreatedBy">The name of the administrator who planned it; nobody for the operator's command.</param>
/// <param name="EndedAt">When it ended.</param>
/// <param name="EndedBy">The name of the administrator who ended it; nobody for the operator's command and the clock.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="IsOpen">Whether it has not ended.</param>
/// <param name="Phase">Where the cabinet stands because of it now; <c>None</c> before it is announced and once it is over.</param>
/// <param name="Overrun">Whether it goes on after its planned end.</param>
/// <param name="Revision">The number of its state: a change names the one it was made from.</param>
public sealed record MaintenanceWindowDto(
    Guid Id,
    MaintenanceMode Mode,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset AnnouncedFrom,
    bool EndsAutomatically,
    string? MessageUk,
    string? MessageEn,
    DateTimeOffset CreatedAt,
    string? CreatedBy,
    DateTimeOffset? EndedAt,
    string? EndedBy,
    MaintenanceOutcome? Outcome,
    bool IsOpen,
    MaintenancePhase Phase,
    bool Overrun,
    int Revision);
