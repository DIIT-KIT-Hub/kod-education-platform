using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Verification.Domain;

/// <summary>
/// The public verification code of a document: whoever reads its address from a printed copy learns whether the document
/// exists, its state and who signed it. The code itself is kept only encrypted (it is shown again on every copy) and as
/// its SHA-256 (it is looked up by it). A document has one code in force; a revoked one stays, so its address never works
/// again.
/// </summary>
public sealed class DocumentVerificationCode : Entity
{
    /// <summary>
    /// The length of <see cref="CodeHash"/>: a SHA-256 in hexadecimal.
    /// </summary>
    public const int CodeHashLength = 64;

    /// <summary>
    /// Maximum length of <see cref="EncryptedCode"/>.
    /// </summary>
    public const int EncryptedCodeMaxLength = 512;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentVerificationCode"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="codeHash">The SHA-256 of the code.</param>
    /// <param name="encryptedCode">The encrypted code.</param>
    /// <param name="createdById">Who created it.</param>
    /// <param name="createdAt">When.</param>
    public DocumentVerificationCode(Guid documentId, string codeHash, string encryptedCode, Guid createdById, DateTimeOffset createdAt)
    {
        DocumentId = documentId;
        CodeHash = codeHash;
        EncryptedCode = encryptedCode;
        CreatedById = createdById;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentVerificationCode"/> class for EF Core materialization.
    /// </summary>
    private DocumentVerificationCode()
    {
        CodeHash = string.Empty;
        EncryptedCode = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of the code (hexadecimal, lower case).
    /// </summary>
    [AuditMask]
    public string CodeHash { get; private set; }

    /// <summary>
    /// Gets the code encrypted with Data Protection.
    /// </summary>
    [AuditMask]
    public string EncryptedCode { get; private set; }

    /// <summary>
    /// Gets who created the code (a member's identifier).
    /// </summary>
    public Guid CreatedById { get; private set; }

    /// <summary>
    /// Gets the moment the code was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets who revoked the code (a member's identifier).
    /// </summary>
    public Guid? RevokedById { get; private set; }

    /// <summary>
    /// Gets the moment the code was revoked; <see langword="null"/> while it works.
    /// </summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>
    /// Revokes the code: its address answers like an unknown one from now on.
    /// </summary>
    /// <param name="userId">Who revokes it.</param>
    /// <param name="moment">The current moment.</param>
    public void Revoke(Guid userId, DateTimeOffset moment)
    {
        if (RevokedAt is null)
        {
            RevokedAt = moment;
            RevokedById = userId;
        }
    }
}
