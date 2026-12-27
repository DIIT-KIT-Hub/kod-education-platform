using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The announced or running maintenance window as everybody sees it.
/// </summary>
/// <param name="Id">The window: a page remembers by it that its banner was hidden.</param>
/// <param name="Mode">What it closes once it began.</param>
/// <param name="StartsAt">The planned start.</param>
/// <param name="EndsAt">The planned end: an estimate unless the window ends by itself.</param>
/// <param name="EndsAutomatically">Whether the window ends by itself at the planned end.</param>
/// <param name="Overrun">Whether the window goes on after its planned end.</param>
/// <param name="Message">What the administrator tells the people, in the reader's language when there is one.</param>
public sealed record MaintenanceWindowNoticeDto(
    Guid Id,
    MaintenanceMode Mode,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool EndsAutomatically,
    bool Overrun,
    string? Message);
