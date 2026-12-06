namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox message whose handlers run now in this scope (scoped): a reaction that writes into another database keys
/// what it writes by it, so a second delivery of the message (a retry after a later handler failed, or the dispatcher
/// after a delivery that saved its effects but not its inbox rows) changes nothing twice.
/// </summary>
public sealed class DeliveredMessage
{
    /// <summary>
    /// Gets the identifier of the message being delivered, or <see langword="null"/> outside a delivery.
    /// </summary>
    public Guid? Id { get; internal set; }
}
