using System.ComponentModel.DataAnnotations;
using ODC.Modules.Integrations.Scim.Connections.Domain;

namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/integrations/scim-connections</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="UnitId">The unit new people work in.</param>
/// <param name="RoleId">Their role.</param>
/// <param name="LifetimeDays">For how many days the token works.</param>
public sealed record ScimConnectionRequestDto(
    [Display(Name = "Назва з'єднання")][Required][MaxLength(ScimConnection.NameMaxLength)] string Name,
    [Display(Name = "Підрозділ")][Required] Guid? UnitId,
    [Display(Name = "Роль")][Required] Guid? RoleId,
    [Display(Name = "Строк дії")][Required][Range(1, 730)] int? LifetimeDays);
