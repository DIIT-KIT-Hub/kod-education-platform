using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// How a document signed elsewhere came into the cabinet: the file it was brought in, kept byte for byte, and what the
/// server found in its signatures. A document with annexes has one, on the main document.
/// </summary>
public sealed class DocumentImport : Entity
{
    /// <summary>
    /// The most signatures of one file.
    /// </summary>
    public const int MaxSignatures = 100;

    /// <summary>
    /// The signatures.
    /// </summary>
    private readonly List<ImportedSignature> _signatures = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentImport"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="format">The format of the signatures.</param>
    /// <param name="container">The file as it was received.</param>
    /// <param name="importedById">Who brought it in.</param>
    /// <param name="importedAt">When.</param>
    /// <param name="documentDate">The day the document itself bears, if it was told.</param>
    public DocumentImport(Guid documentId, SignatureFormat format, StoredFile container, Guid importedById, DateTimeOffset importedAt, DateOnly? documentDate)
    {
        DocumentId = documentId;
        Format = format;
        Container = container ?? throw new ArgumentNullException(nameof(container));
        ContainerSha256 = container.Sha256;
        ImportedById = importedById;
        ImportedAt = importedAt;
        CheckedAt = importedAt;
        DocumentDate = documentDate;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentImport"/> class for EF Core.
    /// </summary>
    private DocumentImport()
    {
        Container = null!;
        ContainerSha256 = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the format of the signatures.
    /// </summary>
    public SignatureFormat Format { get; private set; }

    /// <summary>
    /// Gets the file as it was received.
    /// </summary>
    public StoredFile Container { get; private set; }

    /// <summary>
    /// Gets the digest of that file, once more by itself: one file is one document of the organization.
    /// </summary>
    public string ContainerSha256 { get; private set; }

    /// <summary>
    /// Gets who brought it in.
    /// </summary>
    public Guid ImportedById { get; private set; }

    /// <summary>
    /// Gets the person who brought it in.
    /// </summary>
    public Member? ImportedBy { get; private set; }

    /// <summary>
    /// Gets when it was brought in.
    /// </summary>
    public DateTimeOffset ImportedAt { get; private set; }

    /// <summary>
    /// Gets when its signatures were last checked.
    /// </summary>
    public DateTimeOffset CheckedAt { get; private set; }

    /// <summary>
    /// Gets the day the document itself bears, if it was told.
    /// </summary>
    public DateOnly? DocumentDate { get; private set; }

    /// <summary>
    /// Gets the signatures in the order of the file.
    /// </summary>
    public IReadOnlyCollection<ImportedSignature> Signatures => _signatures;

    /// <summary>
    /// Records what a check of the file found, in place of what the check before found.
    /// </summary>
    /// <param name="findings">The signatures in the order of the file.</param>
    /// <param name="moment">The moment of the check.</param>
    public void Record(IReadOnlyList<ImportedSignatureFindings> findings, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(findings);
        if (findings.Count is 0 or > MaxSignatures || (_signatures.Count > 0 && _signatures.Count != findings.Count))
        {
            throw new ArgumentException("The findings are not those of the signatures of this file.", nameof(findings));
        }

        for (var i = 0; i < findings.Count; i++)
        {
            if (_signatures.Find(s => s.Order == i + 1) is { } known)
            {
                known.Record(findings[i]);
            }
            else
            {
                _signatures.Add(new ImportedSignature(Id, i + 1, findings[i]));
            }
        }

        CheckedAt = moment;
    }
}
