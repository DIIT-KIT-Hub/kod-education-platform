namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// What the cookie of a person without an account says: which invitation they came by and how far they got.
/// </summary>
/// <param name="OrganizationId">The organization that invited.</param>
/// <param name="InvitationId">The invitation.</param>
/// <param name="CodeHash">The hash of the code they came with: a new code ends the visit of the former one.</param>
/// <param name="ProvenAs">The name the author gave the person, once they proved who they are with their key; else <see langword="null"/>.</param>
/// <param name="StartedAt">When the code was entered.</param>
/// <param name="SeenAt">When the cookie was last written.</param>
public sealed record ExternalSession(Guid OrganizationId, Guid InvitationId, string CodeHash, string? ProvenAs, DateTimeOffset StartedAt, DateTimeOffset SeenAt);
