using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of a document of the organization of the scope.
/// </summary>
public interface IDocumentFacts
{
    /// <summary>
    /// Reads where the signing of a document stands, for the notifications about it.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the document is gone.</returns>
    Task<DocumentSigningFactsDto?> GetSigningAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads whom a comment to a document concerns, for the notification about it.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="commentId">The comment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the comment or the document is gone.</returns>
    Task<DocumentCommentFactsDto?> GetCommentAsync(Guid documentId, Guid commentId, CancellationToken cancellationToken);
}
