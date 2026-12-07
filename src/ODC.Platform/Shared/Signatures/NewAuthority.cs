namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// A CA certificate a held trust list brings.
/// </summary>
/// <param name="Subject">Its subject.</param>
/// <param name="Issuer">Its issuer (the same as the subject for a new root).</param>
/// <param name="Fingerprint">Its SHA-256 fingerprint (upper-case hex): compare it with the one the authority publishes.</param>
/// <param name="NotBefore">The start of its validity.</param>
/// <param name="NotAfter">The end of its validity.</param>
public sealed record NewAuthority(string Subject, string Issuer, string Fingerprint, DateTimeOffset NotBefore, DateTimeOffset NotAfter);
