using ODC.Modules.Documents.Contracts.Dtos;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// What other modules may know of the deal rooms.
/// </summary>
public interface IDealRoomFacts
{
    /// <summary>
    /// Reads a room as it is now.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts, or <see langword="null"/> when there is no such room.</returns>
    Task<DealRoomFactsDto?> GetAsync(Guid roomId, CancellationToken cancellationToken);

    /// <summary>
    /// Whether a room shows a document to its members now: it is still there, and it left its draft or is shown as one.
    /// </summary>
    /// <param name="roomId">The room.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the members see it.</returns>
    Task<bool> ShowsAsync(Guid roomId, Guid documentId, CancellationToken cancellationToken);
}
