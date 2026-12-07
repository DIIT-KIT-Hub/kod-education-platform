namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// The outbox message whose reaction runs in this scope (scoped; every reaction has a scope of its own): a reaction that
/// writes into another database keys what it writes by it, so a second delivery of the message (a retry after a later
/// handler failed, or the dispatcher after a delivery that saved its effects but not its inbox row) changes nothing
/// twice.
/// </summary>
public sealed class DeliveredMessage
{
    /// <summary>
    /// Gets the identifier of the message being delivered, or <see langword="null"/> outside a delivery.
    /// </summary>
    public Guid? Id { get; internal set; }

    /// <summary>
    /// Gets how deep the reaction of this scope is nested in reactions to reactions (0 for a request or a dispatcher
    /// round): past <see cref="OutboxDelivery.MaxDepth"/> the messages a reaction writes are left to the dispatcher.
    /// </summary>
    public int Depth { get; internal set; }
}
