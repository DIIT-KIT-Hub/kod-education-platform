namespace ODC.Modules.Integrations.ApiKeys.Dtos;

/// <summary>
/// A new API key: the only answer that ever holds the key itself.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Token">The key.</param>
/// <param name="ExpiresAt">When it stops working.</param>
public sealed record CreatedApiKeyDto(Guid Id, string Token, DateTimeOffset ExpiresAt);
