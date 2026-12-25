namespace ODC.Platform.Infrastructure.Broker;

/// <summary>
/// A message on its way to the broker.
/// </summary>
/// <param name="Body">The body.</param>
/// <param name="MessageId">Its identifier, if it has one.</param>
/// <param name="TraceParent">The W3C trace context of the work that caused it, if any.</param>
internal sealed record OutgoingMessage(byte[] Body, string? MessageId, string? TraceParent);
