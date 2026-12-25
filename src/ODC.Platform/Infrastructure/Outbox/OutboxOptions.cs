namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The delivery of the outbox (section <c>Outbox</c>).
/// </summary>
public sealed class OutboxOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Outbox";

    /// <summary>
    /// The configuration key of <see cref="Delivery"/> (read while the services are registered).
    /// </summary>
    public const string DeliveryKey = "Outbox:Delivery";

    /// <summary>
    /// Gets or sets who delivers what a request wrote.
    /// </summary>
    public OutboxDeliveryMode Delivery { get; set; } = OutboxDeliveryMode.Inline;
}
