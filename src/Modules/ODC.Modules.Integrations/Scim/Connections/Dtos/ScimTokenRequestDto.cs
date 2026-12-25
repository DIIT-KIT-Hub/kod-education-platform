using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/integrations/scim-connections/{id}/token</c>.
/// </summary>
/// <param name="LifetimeDays">For how many days the new token works.</param>
public sealed record ScimTokenRequestDto([Display(Name = "Строк дії")][Required][Range(1, 730)] int? LifetimeDays);
