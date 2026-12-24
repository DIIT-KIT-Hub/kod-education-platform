namespace ODC.Modules.Notifications.Delivery.Domain;

/// <summary>
/// What became of an immediate delivery of a notification.
/// </summary>
public enum DeliveryState
{
    /// <summary>It waits for its moment (or for a server to finish it).</summary>
    Waiting = 0,

    /// <summary>It was handed over to the channel: no digest repeats it.</summary>
    Sent = 1,

    /// <summary>It was too much at once: the next digest tells of it.</summary>
    Deferred = 2,
}
