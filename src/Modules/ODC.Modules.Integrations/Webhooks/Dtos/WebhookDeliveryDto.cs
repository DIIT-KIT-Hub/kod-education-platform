using ODC.Modules.Integrations.Webhooks.Domain;

namespace ODC.Modules.Integrations.Webhooks.Dtos;

/// <summary>
/// A delivery in the log of a webhook.
/// </summary>
/// <param name="Id">The identifier the other system sees (<c>ODC-Delivery</c>).</param>
/// <param name="EventType">The name of the event.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="Attempts">How many attempts were made.</param>
/// <param name="NextAttemptAt">When the next attempt is due, while it waits for one.</param>
/// <param name="LastAttemptAt">When the last attempt ended.</param>
/// <param name="LastStatusCode">The status the server answered last.</param>
/// <param name="LastFailure">Why the last attempt failed.</param>
/// <param name="CreatedAt">When it was put into the queue.</param>
/// <param name="FinishedAt">When it was delivered or given up.</param>
public sealed record WebhookDeliveryDto(
    Guid Id,
    string EventType,
    WebhookDeliveryStatus Status,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? LastAttemptAt,
    int? LastStatusCode,
    WebhookFailure? LastFailure,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt);
