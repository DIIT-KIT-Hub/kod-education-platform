using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of the steps of a route addressed to positions and groups.
/// </summary>
public interface IRouteFacts
{
    /// <summary>
    /// Reads who is told that a route waits for a position or a group nobody can act for.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when the document waits for no such step any more.</returns>
    Task<DocumentUnfilledFactsDto?> GetUnfilledAsync(Guid documentId, CancellationToken cancellationToken);
}
