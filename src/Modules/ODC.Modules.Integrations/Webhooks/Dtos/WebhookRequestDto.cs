using System.ComponentModel.DataAnnotations;
using ODC.Modules.Integrations.Webhooks.Domain;

namespace ODC.Modules.Integrations.Webhooks.Dtos;

/// <summary>
/// Body of <c>POST /api/v1/integrations/webhooks</c> and <c>PUT /api/v1/integrations/webhooks/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Url">The address: HTTPS, a public DNS name.</param>
/// <param name="Events">The names of the events.</param>
/// <param name="IsActive">Whether events are delivered (left out: they are).</param>
public sealed record WebhookRequestDto(
    [Display(Name = "Назва вебхука")][Required][MaxLength(WebhookSubscription.NameMaxLength)] string Name,
    [Display(Name = "Адреса вебхука")][Required][MaxLength(WebhookAddress.MaxLength)] string Url,
    [Display(Name = "Події")][Required][MinLength(1)][MaxLength(20)] IReadOnlyList<string> Events,
    bool? IsActive);
