using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// What an administrator or the operator asks of a maintenance (<see cref="MaintenanceAdministration"/>).
/// </summary>
/// <param name="Mode">What it closes.</param>
/// <param name="StartsAt">The planned start; nothing means now.</param>
/// <param name="EndsAt">The planned end.</param>
/// <param name="AnnouncedFrom">Since when the pages tell of it; nothing means now.</param>
/// <param name="EndsAutomatically">Whether it ends by itself at the planned end.</param>
/// <param name="MessageUk">What the people are told, in Ukrainian.</param>
/// <param name="MessageEn">The same in English.</param>
public sealed record MaintenancePlan(
    MaintenanceMode Mode,
    DateTimeOffset? StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? AnnouncedFrom,
    bool EndsAutomatically,
    string? MessageUk,
    string? MessageEn);
