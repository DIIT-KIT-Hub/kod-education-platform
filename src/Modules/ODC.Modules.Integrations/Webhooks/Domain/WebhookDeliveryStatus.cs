namespace ODC.Modules.Integrations.Webhooks.Domain;

/// <summary>
/// Where a delivery stands.
/// </summary>
public enum WebhookDeliveryStatus
{
    /// <summary>It waits for its next attempt.</summary>
    Pending,

    /// <summary>The server took it.</summary>
    Delivered,

    /// <summary>Every attempt failed.</summary>
    Dead,
}
