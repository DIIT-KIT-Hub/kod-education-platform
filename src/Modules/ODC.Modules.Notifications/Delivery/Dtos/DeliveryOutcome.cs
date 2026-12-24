namespace ODC.Modules.Notifications.Delivery.Dtos;

/// <summary>
/// What a channel did with a notification.
/// </summary>
internal enum DeliveryOutcome
{
    /// <summary>It was handed over (now, or by an attempt that was cut off afterwards).</summary>
    Sent = 0,

    /// <summary>It is too much at once: the next digest tells of it.</summary>
    Deferred = 1,

    /// <summary>The channel does not reach this person now.</summary>
    Skipped = 2,

    /// <summary>The channel does not answer now: the delivery is tried again once its claim runs out, until it is too old.</summary>
    Retry = 3,
}
