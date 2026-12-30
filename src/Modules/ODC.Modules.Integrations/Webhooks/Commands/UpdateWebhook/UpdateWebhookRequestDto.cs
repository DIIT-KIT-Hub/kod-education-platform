using System.ComponentModel.DataAnnotations;
using ODC.Modules.Integrations.Webhooks.Dtos;

namespace ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;

/// <summary>
/// Body of <c>PUT /api/v1/integrations/webhooks/{id}</c>.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Url">The address: HTTPS, a public DNS name.</param>
/// <param name="Events">The names of the events.</param>
/// <param name="IsActive">Whether events are delivered (left out: they are).</param>
/// <param name="Revision">The revision of the webhook the change was made from.</param>
public sealed record UpdateWebhookRequestDto(
    string Name,
    string Url,
    IReadOnlyList<string> Events,
    bool? IsActive,
    [Display(Name = "Версія запису")][Required] string? Revision) : WebhookRequestDto(Name, Url, Events, IsActive);
