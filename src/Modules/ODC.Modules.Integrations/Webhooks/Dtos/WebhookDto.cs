using ODC.Modules.Integrations.Webhooks.Domain;

namespace ODC.Modules.Integrations.Webhooks.Dtos;

/// <summary>
/// A webhook of the organization; its signing secret is never shown again.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Url">The address.</param>
/// <param name="Events">The names of the events it tells of.</param>
/// <param name="IsActive">Whether events are delivered.</param>
/// <param name="ConsecutiveFailures">How many attempts failed in a row.</param>
/// <param name="DisabledAt">When the cabinet switched it off by itself.</param>
/// <param name="DisabledReason">Why the cabinet switched it off.</param>
/// <param name="CreatedAt">When it was set up.</param>
/// <param name="CreatedByName">Who set it up, if the organization still knows the person.</param>
/// <param name="Revision">The revision a change of the webhook names.</param>
public sealed record WebhookDto(
    Guid Id,
    string Name,
    string Url,
    IReadOnlyList<string> Events,
    bool IsActive,
    int ConsecutiveFailures,
    DateTimeOffset? DisabledAt,
    WebhookDisabling? DisabledReason,
    DateTimeOffset CreatedAt,
    string? CreatedByName,
    string Revision);
