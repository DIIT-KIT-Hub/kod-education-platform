using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// The evidence of a signed acknowledgement: the statement the person signed and their signature. It is no signature of the
/// document: the document, its route and its chain of signatures stay as they are.
/// </summary>
public sealed class AcquaintanceSignature : Entity
{
    /// <summary>
    /// The longest name of an issuer kept.
    /// </summary>
    public const int IssuerMaxLength = 512;

    /// <summary>
    /// The longest serial number kept.
    /// </summary>
    public const int SerialNumberMaxLength = 128;

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceSignature"/> class.
    /// </summary>
    /// <param name="entryId">Whose acknowledgement it is.</param>
    /// <param name="statement">The statement (UTF-8).</param>
    /// <param name="signature">The signature file: an enveloped CAdES of the statement.</param>
    /// <param name="certificateIssuer">Who issued the certificate it was verified with.</param>
    /// <param name="certificateSerialNumber">The serial number of that certificate.</param>
    /// <param name="signedAt">When it was received and verified.</param>
    internal AcquaintanceSignature(Guid entryId, byte[] statement, byte[] signature, string certificateIssuer, string certificateSerialNumber, DateTimeOffset signedAt)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(certificateIssuer);
        ArgumentNullException.ThrowIfNull(certificateSerialNumber);
        EntryId = entryId;
        Statement = statement;
        Signature = signature;
        CertificateIssuer = certificateIssuer.Length > IssuerMaxLength ? certificateIssuer[..IssuerMaxLength] : certificateIssuer;
        CertificateSerialNumber = certificateSerialNumber.Length > SerialNumberMaxLength ? certificateSerialNumber[..SerialNumberMaxLength] : certificateSerialNumber;
        SignedAt = signedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceSignature"/> class for EF Core materialization.
    /// </summary>
    private AcquaintanceSignature()
    {
        Statement = [];
        Signature = [];
        CertificateIssuer = string.Empty;
        CertificateSerialNumber = string.Empty;
    }

    /// <summary>
    /// Gets the entry of the person.
    /// </summary>
    public Guid EntryId { get; private set; }

    /// <summary>
    /// Gets the statement they signed.
    /// </summary>
    [AuditMask]
    public byte[] Statement { get; private set; }

    /// <summary>
    /// Gets the signature file, which holds the statement too.
    /// </summary>
    [AuditMask]
    public byte[] Signature { get; private set; }

    /// <summary>
    /// Gets who issued the certificate.
    /// </summary>
    public string CertificateIssuer { get; private set; }

    /// <summary>
    /// Gets the serial number of the certificate.
    /// </summary>
    public string CertificateSerialNumber { get; private set; }

    /// <summary>
    /// Gets when the signature was received and verified.
    /// </summary>
    public DateTimeOffset SignedAt { get; private set; }
}
