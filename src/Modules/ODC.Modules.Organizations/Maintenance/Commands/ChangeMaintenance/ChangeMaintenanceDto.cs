using System.ComponentModel.DataAnnotations;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;

namespace ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;

/// <summary>
/// Body of <c>PUT /api/v1/maintenance/windows/{id}</c>: the whole window as it is to be.
/// </summary>
/// <param name="Mode">What it closes.</param>
/// <param name="StartsAt">The planned start; nothing: now.</param>
/// <param name="EndsAt">The planned end.</param>
/// <param name="AnnouncedFrom">Since when the pages tell of it; nothing: now.</param>
/// <param name="EndsAutomatically">Whether it ends by itself at the planned end.</param>
/// <param name="MessageUk">What the people are told, in Ukrainian. Public.</param>
/// <param name="MessageEn">The same in English.</param>
/// <param name="Revision">The revision of the window that was shown.</param>
public sealed record ChangeMaintenanceDto(
    [Display(Name = "Режим обслуговування")][Required] MaintenanceMode? Mode,
    [Display(Name = "Початок обслуговування")] DateTimeOffset? StartsAt,
    [Display(Name = "Плановий кінець обслуговування")][Required] DateTimeOffset? EndsAt,
    [Display(Name = "Показувати оголошення з")] DateTimeOffset? AnnouncedFrom,
    [Display(Name = "Завершити автоматично")][Required] bool? EndsAutomatically,
    [Display(Name = "Повідомлення українською")][MaxLength(MaintenanceWindow.MessageMaxLength)] string? MessageUk,
    [Display(Name = "Повідомлення англійською")][MaxLength(MaintenanceWindow.MessageMaxLength)] string? MessageEn,
    [Display(Name = "Версія обслуговування")][Required] int? Revision)
{
    /// <summary>
    /// Turns the body, once it was checked, into the plan. PostgreSQL keeps moments in UTC, whatever offset they came with.
    /// </summary>
    /// <returns>The plan.</returns>
    internal MaintenancePlan ToPlan() => new(
        Mode!.Value,
        StartsAt?.ToUniversalTime(),
        EndsAt!.Value.ToUniversalTime(),
        AnnouncedFrom?.ToUniversalTime(),
        EndsAutomatically!.Value,
        MessageUk,
        MessageEn);
}
