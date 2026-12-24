namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The digest by which a signature names its signer's certificate, of an algorithm .NET does not compute: the provider's library
/// compares it (<see cref="INationalSignatures.HashAsync"/>, review R3-C03).
/// </summary>
/// <param name="Algorithm">The digest's identifier.</param>
/// <param name="Value">The digest.</param>
internal sealed record CertificateDigest(string Algorithm, byte[] Value);
