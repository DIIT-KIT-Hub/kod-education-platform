namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// A new token of a connection: the only answer that ever holds it.
/// </summary>
/// <param name="Id">The connection.</param>
/// <param name="Token">The token.</param>
/// <param name="BaseUrl">The base address of SCIM in this organization.</param>
/// <param name="ExpiresAt">When the token stops working.</param>
public sealed record ScimTokenDto(Guid Id, string Token, string BaseUrl, DateTimeOffset ExpiresAt);
