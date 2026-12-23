namespace ODC.Modules.Identity.Profile.Services;

/// <summary>
/// What the token of a replacement of the authenticator carries (<see cref="AuthenticatorDrafts"/>).
/// </summary>
/// <param name="UserId">The account.</param>
/// <param name="StampFingerprint">The fingerprint of the security stamp the replacement was confirmed under.</param>
/// <param name="Key">The new key (Base32).</param>
internal sealed record AuthenticatorDraft(Guid UserId, string StampFingerprint, string Key);
