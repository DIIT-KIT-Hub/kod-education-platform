namespace ODC.Modules.Integrations.Scim.Connections.Dtos;

/// <summary>
/// A provisioning connection in a list; its token is never shown again.
/// </summary>
/// <param name="Id">The connection.</param>
/// <param name="Name">Its name.</param>
/// <param name="Beginning">The first characters of its token.</param>
/// <param name="UnitName">The unit new people work in; empty when it is gone.</param>
/// <param name="RoleName">Their role; empty when it is gone.</param>
/// <param name="CreatedByName">Who created it, while their account exists.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="ExpiresAt">When its token stops working.</param>
/// <param name="LastUsedAt">When it was last used, to a few minutes.</param>
/// <param name="EndedAt">When it was revoked.</param>
public sealed record ScimConnectionDto(
    Guid Id,
    string Name,
    string Beginning,
    string UnitName,
    string RoleName,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset? EndedAt);
