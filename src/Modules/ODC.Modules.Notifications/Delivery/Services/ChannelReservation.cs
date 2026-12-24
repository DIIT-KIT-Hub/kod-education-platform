namespace ODC.Modules.Notifications.Delivery.Services;

/// <summary>
/// Whether a message of a channel may leave now (<see cref="ChannelMessages"/>).
/// </summary>
internal enum ChannelReservation
{
    /// <summary>It may: its record is written.</summary>
    Granted = 0,

    /// <summary>It left already, or an attempt that was cut off may have sent it.</summary>
    AlreadySent = 1,

    /// <summary>The person was told enough lately, of this item or at all.</summary>
    TooMany = 2,
}
