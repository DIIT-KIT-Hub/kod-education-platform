namespace ODC.Channels.Core.Protocol;

/// <summary>
/// The next commands of a bot; none when nobody wrote while the gateway waited.
/// </summary>
/// <param name="Updates">The commands.</param>
public sealed record UpdatesAnswer(IReadOnlyList<GatewayUpdate> Updates);
