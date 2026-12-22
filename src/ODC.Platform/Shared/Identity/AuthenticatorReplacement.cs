namespace ODC.Platform.Shared.Identity;

/// <summary>
/// A new authenticator of an account, confirmed by the former second factor.
/// </summary>
/// <param name="Key">The new key (Base32).</param>
/// <param name="Code">The first code the new authenticator shows.</param>
/// <param name="StampFingerprint">The fingerprint of the security stamp the replacement was confirmed under: the key is
/// taken only while the account still has that stamp, so once.</param>
public sealed record AuthenticatorReplacement(string Key, string Code, string StampFingerprint);
