namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// When a channel tells a person of a category of notifications.
/// </summary>
public enum DeliveryMode
{
    /// <summary>Never: they are seen in the cabinet only.</summary>
    Off = 0,

    /// <summary>One message soon after the event.</summary>
    Immediately = 1,

    /// <summary>In the summary of the day.</summary>
    Digest = 2,
}
