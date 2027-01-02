namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// What a person without an account signs to show their key.
/// </summary>
/// <param name="InvitationId">The invitation.</param>
/// <param name="Organization">The name of the organization that invited.</param>
/// <param name="SiteUrl">The address of the cabinet.</param>
/// <param name="Nonce">The random code (hexadecimal).</param>
/// <param name="IssuedAt">When it was issued, to the second.</param>
public sealed record ExternalChallenge(Guid InvitationId, string Organization, string SiteUrl, string Nonce, DateTimeOffset IssuedAt);
