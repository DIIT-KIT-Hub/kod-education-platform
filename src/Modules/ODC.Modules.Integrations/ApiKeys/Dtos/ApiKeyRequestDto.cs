using System.ComponentModel.DataAnnotations;
using ODC.Modules.Integrations.ApiKeys.Domain;

namespace ODC.Modules.Integrations.ApiKeys.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/integrations/api-keys</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Scopes">The codes of the permissions the key may use.</param>
/// <param name="LifetimeDays">In how many days the key ends.</param>
public sealed record ApiKeyRequestDto(
    [Display(Name = "Назва ключа API")][Required][MaxLength(ApiKey.NameMaxLength)] string Name,
    [Display(Name = "Дозволи ключа")][Required][MinLength(1)][MaxLength(20)] IReadOnlyList<string> Scopes,
    [Display(Name = "Строк дії")][Required][Range(1, 730)] int? LifetimeDays);
