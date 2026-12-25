using System.Security.Cryptography;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.External.Domain;

/// <summary>
/// The evidence that a person without an account showed the key an invitation names: the cabinet's statement with their
/// signature. Rows are only added; a statement proves once.
/// </summary>
public sealed class ExternalProof : Entity
{
    /// <summary>
    /// The unique index of the statements.
    /// </summary>
    public const string StatementHashIndex = "ix_external_proofs_statement_hash";

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalProof"/> class.
    /// </summary>
    /// <param name="invitation">The invitation, already marked with the certificate.</param>
    /// <param name="statement">The statement.</param>
    /// <param name="signature">The signature over it.</param>
    /// <param name="provenAt">The current moment.</param>
    internal ExternalProof(ExternalInvitation invitation, byte[] statement, byte[] signature, DateTimeOffset provenAt)
    {
        InvitationId = invitation.Id;
        DocumentId = invitation.DocumentId;
        Statement = statement;
        StatementHash = SHA256.HashData(statement);
        Signature = signature;
        CertificateIssuer = invitation.CertificateIssuer ?? string.Empty;
        CertificateSerialNumber = invitation.CertificateSerialNumber ?? string.Empty;
        ProvenAt = provenAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ExternalProof"/> class for EF Core materialization.
    /// </summary>
    private ExternalProof()
    {
        Statement = [];
        StatementHash = [];
        Signature = [];
        CertificateIssuer = string.Empty;
        CertificateSerialNumber = string.Empty;
    }

    /// <summary>
    /// Gets the invitation.
    /// </summary>
    public Guid InvitationId { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the statement (UTF-8).
    /// </summary>
    [AuditMask]
    public byte[] Statement { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the statement.
    /// </summary>
    [AuditMask]
    public byte[] StatementHash { get; private set; }

    /// <summary>
    /// Gets the signature (CAdES with the statement inside).
    /// </summary>
    [AuditMask]
    public byte[] Signature { get; private set; }

    /// <summary>
    /// Gets the issuer of the certificate.
    /// </summary>
    public string CertificateIssuer { get; private set; }

    /// <summary>
    /// Gets the serial number of the certificate.
    /// </summary>
    public string CertificateSerialNumber { get; private set; }

    /// <summary>
    /// Gets when the server verified it.
    /// </summary>
    public DateTimeOffset ProvenAt { get; private set; }
}
