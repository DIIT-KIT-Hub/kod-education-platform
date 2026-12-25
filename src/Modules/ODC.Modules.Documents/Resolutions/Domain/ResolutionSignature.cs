using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Resolutions.Domain;

/// <summary>
/// The evidence that the author of a resolution signed it: the statement the cabinet wrote and their signature. It is no
/// signature of the document. The rows are only added: a resolution changed and signed again keeps what was signed before.
/// </summary>
public sealed class ResolutionSignature : Entity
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
    /// Initializes a new instance of the <see cref="ResolutionSignature"/> class.
    /// </summary>
    /// <param name="resolutionId">The resolution.</param>
    /// <param name="wording">Which wording of it was signed (<see cref="Resolution.Wording"/>).</param>
    /// <param name="evidence">The statement and the signature.</param>
    /// <param name="signedAt">When it was received and verified.</param>
    internal ResolutionSignature(Guid resolutionId, int wording, SignedResolutionStatement evidence, DateTimeOffset signedAt)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ResolutionId = resolutionId;
        Wording = wording;
        Statement = evidence.Statement;
        Signature = evidence.Signature;
        CertificateIssuer = Cut(evidence.CertificateIssuer, IssuerMaxLength);
        CertificateSerialNumber = Cut(evidence.CertificateSerialNumber, SerialNumberMaxLength);
        SignedAt = signedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ResolutionSignature"/> class for EF Core materialization.
    /// </summary>
    private ResolutionSignature()
    {
        Statement = [];
        Signature = [];
        CertificateIssuer = string.Empty;
        CertificateSerialNumber = string.Empty;
    }

    /// <summary>
    /// Gets the resolution; its author is who signed.
    /// </summary>
    public Guid ResolutionId { get; private set; }

    /// <summary>
    /// Gets which wording of the resolution was signed.
    /// </summary>
    public int Wording { get; private set; }

    /// <summary>
    /// Gets the statement the author signed.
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

    /// <summary>
    /// Cuts a text of a certificate to what its column takes.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="length">The longest one.</param>
    /// <returns>The text, or its beginning.</returns>
    private static string Cut(string value, int length) => value.Length > length ? value[..length] : value;
}
