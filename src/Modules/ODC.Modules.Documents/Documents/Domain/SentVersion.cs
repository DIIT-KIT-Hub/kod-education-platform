using ODC.Platform.Shared.Domain.Organization;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A document as it was last sent to its signers, kept from the author's first change of a returned document until it is
/// sent again (review R2-C02): whoever sees the document only as its signer reads this version meanwhile, never the texts,
/// the route or the file being corrected.
/// </summary>
public sealed class SentVersion : Entity
{
    /// <summary>
    /// The route as it stood when the document came back.
    /// </summary>
    private readonly List<SentVersionSigner> _signers = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersion"/> class.
    /// </summary>
    /// <param name="document">The document, not changed since it was sent.</param>
    internal SentVersion(Document document)
    {
        DocumentId = document.Id;
        Title = document.Title;
        Description = document.Description;
        Kind = document.Kind;
        OrganizationUnitId = document.OrganizationUnitId;
        SigningMode = document.SigningMode;
        SignatureFormat = document.SignatureFormat;
        SignaturePackaging = document.SignaturePackaging;
        SignatureLevel = document.SignatureLevel;
        File = document.File;
        _signers.AddRange(document.Signers.Select(s => new SentVersionSigner(Id, s)));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersion"/> class for EF Core materialization.
    /// </summary>
    private SentVersion()
    {
        Title = string.Empty;
        SignatureLevel = string.Empty;
        File = null!;
    }

    /// <summary>
    /// Gets the document identifier.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// Gets the description.
    /// </summary>
    [AuditMask]
    public string? Description { get; private set; }

    /// <summary>
    /// Gets the document kind.
    /// </summary>
    public DocumentKind Kind { get; private set; }

    /// <summary>
    /// Gets the identifier of the unit the document belonged to.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the unit the document belonged to.
    /// </summary>
    public OrganizationUnit? OrganizationUnit { get; private set; }

    /// <summary>
    /// Gets the signing order.
    /// </summary>
    public SigningMode SigningMode { get; private set; }

    /// <summary>
    /// Gets the signature format of the route.
    /// </summary>
    public SignatureFormat SignatureFormat { get; private set; }

    /// <summary>
    /// Gets the packaging of the route's signatures.
    /// </summary>
    public SignaturePackaging SignaturePackaging { get; private set; }

    /// <summary>
    /// Gets the signature level of the route.
    /// </summary>
    public string SignatureLevel { get; private set; }

    /// <summary>
    /// Gets the document file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the route with the decisions made on it.
    /// </summary>
    public IReadOnlyCollection<SentVersionSigner> Signers => _signers;
}
