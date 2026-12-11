namespace ODC.Platform.Infrastructure.Outbox;

/// <summary>
/// A dead outbox message as the operator sees it (<see cref="OutboxAdministration"/>): never its payload.
/// </summary>
/// <param name="Id">The message.</param>
/// <param name="Type">The event's stable name.</param>
/// <param name="OccurredAt">When it was written.</param>
/// <param name="Attempts">The failed deliveries.</param>
/// <param name="DeadAt">When it was given up.</param>
/// <param name="Error">The last error.</param>
public sealed record DeadOutboxMessage(Guid Id, string Type, DateTimeOffset OccurredAt, int Attempts, DateTimeOffset? DeadAt, string? Error)
{
    /// <summary>
    /// Describes a message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>Its description.</returns>
    internal static DeadOutboxMessage Of(OutboxMessage message) => new(message.Id, message.Type, message.OccurredAt, message.Attempts, message.DeadAt, message.Error);
}
