using ODC.Modules.Documents.Documents.Seals.Dtos;

namespace ODC.Modules.Documents.Documents.Dtos;

/// <summary>
/// What a signer needs to add the next signature: the version to add it to and how long the turn is held.
/// </summary>
/// <param name="BaseSignatureId">The newest signature to add the new one to (cumulative formats), or <see langword="null"/>.</param>
/// <param name="BaseSha256">The SHA-256 of that signature's file, checked by the browser before signing.</param>
/// <param name="Profile">The signature the route asks for: the author's format, packaging and level.</param>
/// <param name="SignatureCount">The number of signatures the base file must already hold.</param>
/// <param name="TurnExpiresAt">The moment the signing turn ends.</param>
/// <param name="Seal">The organization whose seal the step asks for, or <see langword="null"/> for the person's own signature.</param>
public sealed record SigningSessionDto(
    Guid? BaseSignatureId,
    string? BaseSha256,
    SignatureProfileDto Profile,
    int SignatureCount,
    DateTimeOffset TurnExpiresAt,
    SealingOrganizationDto? Seal = null);
