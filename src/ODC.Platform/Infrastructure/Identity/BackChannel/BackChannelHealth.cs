namespace ODC.Platform.Infrastructure.Identity.BackChannel;

/// <summary>
/// How the authentication server is.
/// </summary>
/// <param name="Signs">Whether its signing key makes signatures.</param>
/// <param name="KeyId">The identifier (<c>kid</c>) of that key: a web process that does not have its public half would refuse
/// every token it issues.</param>
public sealed record BackChannelHealth(bool Signs, string KeyId);
