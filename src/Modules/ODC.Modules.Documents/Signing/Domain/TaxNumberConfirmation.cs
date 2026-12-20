using System.Security.Cryptography;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// The evidence of a taxpayer number bound to an account (review R2-W02): the statement of the cabinet's challenge the
/// owner signed and the signature itself (an enveloped CAdES holding the statement), kept in the master database when
/// the signature confirmed the number (<c>SignerTaxNumbers.ConfirmAsync</c>). Whoever disputes the binding later — the
/// owner of the number whose other account was refused as taken — can have the signature checked again: it names the
/// account, its e-mail and identifier, the number and the moment, and only the key's holder could make it. Rows are only
/// added, never changed; a number changed or confirmed again later adds a row of its own. The statement and the signature
/// are masked in the audit trail's record of changes (they name the number; <see cref="AuditMaskAttribute"/>). Each
/// statement confirms once (review R2-W03): its SHA-256 (<see cref="StatementHash"/>) is unique, so the same challenge
/// and signature sent again within the challenge's ten minutes — after an administrator took the number away and typed
/// it again — bind nothing a second time.
/// </summary>
public sealed class TaxNumberConfirmation : Entity
{
    /// <summary>
    /// The longest name of the certificate's issuer kept.
    /// </summary>
    public const int IssuerMaxLength = 1024;

    /// <summary>
    /// The longest serial number of the certificate kept.
    /// </summary>
    public const int SerialNumberMaxLength = 128;

    /// <summary>
    /// The unique index of the statements' digests: a statement (its one-time code) confirms once.
    /// </summary>
    public const string StatementHashIndex = "ix_tax_number_confirmations_statement_hash";

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxNumberConfirmation"/> class.
    /// </summary>
    /// <param name="userId">The account the number was bound to.</param>
    /// <param name="statement">The statement the owner signed (the challenge's data, UTF-8).</param>
    /// <param name="signature">The signature file (an enveloped CAdES of the statement).</param>
    /// <param name="certificateIssuer">The issuer of the certificate the signature was verified with.</param>
    /// <param name="certificateSerialNumber">The serial number of that certificate.</param>
    /// <param name="confirmedAt">When the number was bound.</param>
    public TaxNumberConfirmation(Guid userId, byte[] statement, byte[] signature, string certificateIssuer, string certificateSerialNumber, DateTimeOffset confirmedAt)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentOutOfRangeException.ThrowIfZero(statement.Length, nameof(statement));
        ArgumentOutOfRangeException.ThrowIfZero(signature.Length, nameof(signature));
        ArgumentNullException.ThrowIfNull(certificateIssuer);
        ArgumentNullException.ThrowIfNull(certificateSerialNumber);
        UserId = userId;
        Statement = statement;
        Signature = signature;
        StatementHash = HashOf(statement);
        CertificateIssuer = certificateIssuer.Length > IssuerMaxLength ? certificateIssuer[..IssuerMaxLength] : certificateIssuer;
        CertificateSerialNumber = certificateSerialNumber.Length > SerialNumberMaxLength ? certificateSerialNumber[..SerialNumberMaxLength] : certificateSerialNumber;
        ConfirmedAt = confirmedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxNumberConfirmation"/> class for EF Core.
    /// </summary>
    private TaxNumberConfirmation()
    {
        Statement = [];
        Signature = [];
        CertificateIssuer = string.Empty;
        CertificateSerialNumber = string.Empty;
    }

    /// <summary>
    /// Gets the account the number was bound to.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the statement the owner signed (the challenge's data: the cabinet, the number, the account's e-mail and
    /// identifier, a one-time code and the moment, UTF-8).
    /// </summary>
    [AuditMask]
    public byte[] Statement { get; private set; }

    /// <summary>
    /// Gets the signature file: an enveloped CAdES signature holding <see cref="Statement"/>.
    /// </summary>
    [AuditMask]
    public byte[] Signature { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of <see cref="Statement"/>, unique (<see cref="StatementHashIndex"/>): a statement confirms once.
    /// Null only for a row a replay wrote before review R2-W03 (the migration kept the digest of its first row).
    /// </summary>
    [AuditMask]
    public byte[]? StatementHash { get; private set; }

    /// <summary>
    /// Gets the issuer of the certificate the signature was verified with.
    /// </summary>
    public string CertificateIssuer { get; private set; }

    /// <summary>
    /// Gets the serial number of that certificate.
    /// </summary>
    public string CertificateSerialNumber { get; private set; }

    /// <summary>
    /// Gets when the number was bound.
    /// </summary>
    public DateTimeOffset ConfirmedAt { get; private set; }

    /// <summary>
    /// The digest a statement is kept under (<see cref="StatementHash"/>).
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns>Its SHA-256.</returns>
    public static byte[] HashOf(byte[] statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return SHA256.HashData(statement);
    }
}
