using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A link of a document that lives to one that was destroyed.
/// </summary>
/// <param name="documentId">The document that lives.</param>
/// <param name="destroyedDocumentId">The destroyed one.</param>
/// <param name="kind">What the document the link was made from is to the other.</param>
/// <param name="isIncoming">Whether the link was made from the destroyed document.</param>
public sealed class DestroyedDocumentLink(Guid documentId, Guid destroyedDocumentId, DocumentLinkKind kind, bool isIncoming) : Entity
{
    /// <summary>
    /// Gets the document that lives.
    /// </summary>
    public Guid DocumentId { get; private set; } = documentId;

    /// <summary>
    /// Gets the destroyed document.
    /// </summary>
    public Guid DestroyedDocumentId { get; private set; } = destroyedDocumentId;

    /// <summary>
    /// Gets what the document the link was made from is to the other.
    /// </summary>
    public DocumentLinkKind Kind { get; private set; } = kind;

    /// <summary>
    /// Gets a value indicating whether the link was made from the destroyed document.
    /// </summary>
    public bool IsIncoming { get; private set; } = isIncoming;
}
