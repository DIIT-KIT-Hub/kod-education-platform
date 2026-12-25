using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// A document as it was last sent to its participants, kept from the author's first change of a returned document until it is
/// sent again (review R2-C02): whoever sees the document only as a participant of its route reads this version meanwhile, never the texts,
/// the route or the file being corrected.
/// </summary>
public sealed class SentVersion : Entity
{
    /// <summary>
    /// The route as it stood when the document came back.
    /// </summary>
    private readonly List<SentVersionSigner> _signers = [];

    /// <summary>
    /// The people without an account on that route.
    /// </summary>
    private readonly List<SentVersionInvited> _invited = [];

    /// <summary>
    /// The tags the document had.
    /// </summary>
    private readonly List<SentVersionTag> _tags = [];

    /// <summary>
    /// The counterparties the document named.
    /// </summary>
    private readonly List<SentVersionCounterparty> _counterparties = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersion"/> class.
    /// </summary>
    /// <param name="document">The document, not changed since it was sent.</param>
    internal SentVersion(Document document)
    {
        DocumentId = document.Id;
        Title = document.Title;
        Description = document.Description;
        DocumentTypeId = document.DocumentTypeId;
        Fields = document.Fields;
        ConditionalStages = document.ConditionalStages;
        OrganizationUnitId = document.OrganizationUnitId;
        SignatureFormat = document.SignatureFormat;
        SignaturePackaging = document.SignaturePackaging;
        SignatureLevel = document.SignatureLevel;
        SignatureInternational = document.SignatureInternational;
        File = document.File;
        var addresses = document.Addresses.ToDictionary(static a => a.Id, static a => a.Name);
        _signers.AddRange(document.Signers.Select(s => new SentVersionSigner(Id, s, s.AddressId is { } address ? addresses.GetValueOrDefault(address) : null)));
        _invited.AddRange(document.InvitedSigners.Select(i => new SentVersionInvited(Id, i)));
        _tags.AddRange(document.Tags.Select(t => new SentVersionTag(Id, t.Tag)));
        _counterparties.AddRange(document.Counterparties.Select(c => new SentVersionCounterparty(Id, c.CounterpartyId)));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SentVersion"/> class for EF Core materialization.
    /// </summary>
    private SentVersion()
    {
        Title = string.Empty;
        Fields = [];
        ConditionalStages = [];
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
    /// Gets the identifier of the type.
    /// </summary>
    public Guid DocumentTypeId { get; private set; }

    /// <summary>
    /// Gets the type.
    /// </summary>
    public DocumentType? DocumentType { get; private set; }

    /// <summary>
    /// Gets the values of the type's own fields.
    /// </summary>
    public IReadOnlyList<DocumentFieldValue> Fields { get; private set; }

    /// <summary>
    /// Gets the conditional stages of the route, those skipped as it was sent among them.
    /// </summary>
    public IReadOnlyList<ConditionalStage> ConditionalStages { get; private set; }

    /// <summary>
    /// Gets the tags.
    /// </summary>
    public IReadOnlyCollection<SentVersionTag> Tags => _tags;

    /// <summary>
    /// Gets the counterparties.
    /// </summary>
    public IReadOnlyCollection<SentVersionCounterparty> Counterparties => _counterparties;

    /// <summary>
    /// Gets the identifier of the unit the document belonged to.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the unit the document belonged to.
    /// </summary>
    public OrganizationUnit? OrganizationUnit { get; private set; }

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
    /// Gets a value indicating whether the document was sent for recipients in the EU.
    /// </summary>
    public bool SignatureInternational { get; private set; }

    /// <summary>
    /// Gets the document file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the route with the decisions made on it.
    /// </summary>
    public IReadOnlyCollection<SentVersionSigner> Signers => _signers;

    /// <summary>
    /// Gets the people without an account on the route, with their decisions.
    /// </summary>
    public IReadOnlyCollection<SentVersionInvited> InvitedSigners => _invited;
}
