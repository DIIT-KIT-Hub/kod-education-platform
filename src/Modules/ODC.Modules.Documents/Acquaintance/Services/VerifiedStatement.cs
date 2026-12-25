using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// A verified signature of a statement of acquaintance.
/// </summary>
/// <param name="Statement">The statement that was signed.</param>
/// <param name="Signature">The signature file.</param>
/// <param name="Certificate">The certificate it was verified with.</param>
internal sealed record VerifiedStatement(StatementToSign Statement, byte[] Signature, SignerCertificate Certificate);
