using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// What a person without an account signs to show their key.
/// </summary>
/// <param name="InvitationId">The invitation.</param>
/// <param name="Organization">The name of the organization that invited.</param>
/// <param name="SiteUrl">The address of the cabinet.</param>
/// <param name="Nonce">The random code (hexadecimal).</param>
/// <param name="IssuedAt">When it was issued, to the second.</param>
/// <param name="Format">
/// The format a person with a certificate issued in the EU signs the statement in, in a program of their own (the format of
/// the document's route), or <see langword="null"/> for a statement signed in the browser.
/// </param>
/// <param name="Length">The length of the statement's PDF, when it is one: the signed file must begin with exactly these bytes.</param>
/// <param name="Sha256">The SHA-256 of that PDF (lower-case hexadecimal).</param>
public sealed record ExternalChallenge(Guid InvitationId, string Organization, string SiteUrl, string Nonce, DateTimeOffset IssuedAt, SignatureFormat? Format = null, int? Length = null, string? Sha256 = null);
