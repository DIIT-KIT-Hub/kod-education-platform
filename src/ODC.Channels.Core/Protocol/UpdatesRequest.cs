namespace ODC.Channels.Core.Protocol;

/// <summary>
/// Asks for the next commands of a bot.
/// </summary>
/// <param name="Offset">The first update not read yet: the gateway remembers none.</param>
public sealed record UpdatesRequest(long Offset);
