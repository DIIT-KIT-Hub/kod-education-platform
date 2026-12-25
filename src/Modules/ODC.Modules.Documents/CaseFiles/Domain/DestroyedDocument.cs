using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// What is left of a destroyed document: its number, date, title and type, the digest of its file and the act. It has the
/// identifier the document had and names nobody who took part in it.
/// </summary>
public sealed class DestroyedDocument : Entity
{
    /// <summary>
    /// Maximum length of <see cref="TypeName"/>.
    /// </summary>
    public const int TypeNameMaxLength = 200;

    /// <summary>
    /// Initializes a new instance of the <see cref="DestroyedDocument"/> class.
    /// </summary>
    /// <param name="document">The document, with its type loaded.</param>
    /// <param name="caseFileId">The case it was in.</param>
    /// <param name="actId">The act it is destroyed by.</param>
    /// <param name="moment">The current moment.</param>
    internal DestroyedDocument(Document document, Guid caseFileId, Guid actId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(document);
        Id = document.Id;
        RegistrationNumber = document.RegistrationNumber;
        RegisteredAt = document.CreatedAt;
        Title = document.Title;
        TypeName = document.DocumentType?.Name ?? string.Empty;
        IsBuiltInType = document.DocumentType?.IsBuiltIn == true;
        OrganizationUnitId = document.OrganizationUnitId;
        PackageId = document.PackageId;
        FileSha256 = document.File.Sha256;
        SignatureCount = document.Signatures.Count;
        CaseFileId = caseFileId;
        ActId = actId;
        DestroyedAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DestroyedDocument"/> class for EF Core materialization.
    /// </summary>
    private DestroyedDocument()
    {
        RegistrationNumber = string.Empty;
        Title = string.Empty;
        TypeName = string.Empty;
        FileSha256 = string.Empty;
    }

    /// <summary>
    /// Gets the registration number; no other document ever gets it.
    /// </summary>
    public string RegistrationNumber { get; private set; }

    /// <summary>
    /// Gets when the document was registered.
    /// </summary>
    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// Gets the name of its type.
    /// </summary>
    public string TypeName { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the type was a built-in one, whose name is translated.
    /// </summary>
    public bool IsBuiltInType { get; private set; }

    /// <summary>
    /// Gets the unit the document belonged to: whoever sees the documents of the unit sees this record.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the main document, when it was an annex.
    /// </summary>
    public Guid? PackageId { get; private set; }

    /// <summary>
    /// Gets the SHA-256 of its file.
    /// </summary>
    public string FileSha256 { get; private set; }

    /// <summary>
    /// Gets how many signatures it had.
    /// </summary>
    public int SignatureCount { get; private set; }

    /// <summary>
    /// Gets the case it was in.
    /// </summary>
    public Guid CaseFileId { get; private set; }

    /// <summary>
    /// Gets the act it was destroyed by.
    /// </summary>
    public Guid ActId { get; private set; }

    /// <summary>
    /// Gets when it was destroyed.
    /// </summary>
    public DateTimeOffset DestroyedAt { get; private set; }
}
