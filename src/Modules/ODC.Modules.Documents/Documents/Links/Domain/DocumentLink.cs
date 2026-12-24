using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Links.Domain;

/// <summary>
/// A link from a document to another one of the same database. The author of the first one makes it; both cards show it.
/// </summary>
public sealed class DocumentLink : Entity
{
    /// <summary>
    /// How many links a document may have to others.
    /// </summary>
    public const int MaxPerDocument = 50;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentLink"/> class.
    /// </summary>
    /// <param name="fromId">The document the link is made from.</param>
    /// <param name="toId">The other document.</param>
    /// <param name="kind">What the first one is to the other.</param>
    /// <param name="createdAt">The current moment.</param>
    public DocumentLink(Guid fromId, Guid toId, DocumentLinkKind kind, DateTimeOffset createdAt)
    {
        if (fromId == toId)
        {
            throw new DomainException(Texts.T("Документ не можна пов'язати із самим собою."));
        }

        FromId = fromId;
        ToId = toId;
        Kind = kind;
        CreatedAt = createdAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentLink"/> class for EF Core materialization.
    /// </summary>
    private DocumentLink()
    {
    }

    /// <summary>
    /// Gets the document the link is made from.
    /// </summary>
    public Guid FromId { get; private set; }

    /// <summary>
    /// Gets the other document.
    /// </summary>
    public Guid ToId { get; private set; }

    /// <summary>
    /// Gets what the first document is to the other.
    /// </summary>
    public DocumentLinkKind Kind { get; private set; }

    /// <summary>
    /// Gets when the link was made: a participant does not see one the author adds while correcting a document until it is
    /// sent again.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }
}
