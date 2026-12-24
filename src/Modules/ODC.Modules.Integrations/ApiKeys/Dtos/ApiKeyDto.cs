using ODC.Modules.Integrations.ApiKeys.Domain;

namespace ODC.Modules.Integrations.ApiKeys.Dtos;

/// <summary>
/// An API key in a list; its secret is never shown again.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Beginning">The first characters of the key.</param>
/// <param name="OwnerId">The owner.</param>
/// <param name="OwnerName">The owner's name.</param>
/// <param name="OrganizationCode">The organization the key works in.</param>
/// <param name="OrganizationName">The organization's name.</param>
/// <param name="Scopes">What it may use.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ExpiresAt">When it stops working by itself.</param>
/// <param name="LastUsedAt">The last use, precise to a few minutes.</param>
/// <param name="LastUsedAddress">The address of the last use.</param>
/// <param name="EndedAt">When it ended, or <see langword="null"/> while it works.</param>
/// <param name="EndReason">Why it ended.</param>
public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    string Beginning,
    Guid OwnerId,
    string OwnerName,
    string OrganizationCode,
    string OrganizationName,
    IReadOnlyList<ApiKeyScopeDto> Scopes,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? LastUsedAt,
    string? LastUsedAddress,
    DateTimeOffset? EndedAt,
    ApiKeyEnd? EndReason);
