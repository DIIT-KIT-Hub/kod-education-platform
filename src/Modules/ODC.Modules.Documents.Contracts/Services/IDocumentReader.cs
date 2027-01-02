using ODC.Modules.Documents.Contracts.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Contracts.Services;

/// <summary>
/// Reads the documents of the organization of the scope as the current user sees them, for a module that hands them to a
/// program. Every method is one of the module's own queries through the whole pipeline, so the permission and the visibility are
/// those of the pages; a document the person does not see is not found. Nothing is changed: no view is counted and no
/// notification is answered.
/// </summary>
public interface IDocumentReader
{
    /// <summary>
    /// Gets the names of the selections a list may be asked for.
    /// </summary>
    IReadOnlyList<string> Scopes { get; }

    /// <summary>
    /// Gets the names of the life-cycle states.
    /// </summary>
    IReadOnlyList<string> Statuses { get; }

    /// <summary>
    /// Gets the names of what a route may ask of a person.
    /// </summary>
    IReadOnlyList<string> Roles { get; }

    /// <summary>
    /// Gets the names of what a person of a route has done.
    /// </summary>
    IReadOnlyList<string> ParticipantStates { get; }

    /// <summary>
    /// Gets the names of the events of a history.
    /// </summary>
    IReadOnlyList<string> EventTypes { get; }

    /// <summary>
    /// Reads a page of the register (<c>documents.view</c>).
    /// </summary>
    /// <param name="filter">What is asked for; its names are of <see cref="Scopes"/> and <see cref="Statuses"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or the refusal.</returns>
    Task<Result<PagedResult<DocumentSummaryDto>>> ListAsync(DocumentFilterDto filter, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the facts of a document with its route and links (<c>documents.view</c>).
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or the refusal.</returns>
    Task<Result<DocumentCardDto>> GetAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads what happened to a document (<c>documents.view</c>).
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The history, or the refusal.</returns>
    Task<Result<DocumentTimelineDto>> GetHistoryAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the stored evidence of a document's signatures (<c>documents.view</c>).
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The evidence, or the refusal.</returns>
    Task<Result<DocumentProtocolDto>> GetVerificationAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the types of documents. The caller has checked <c>documents.view</c>: without it this throws.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types.</returns>
    Task<IReadOnlyList<DocumentTypeNameDto>> ListTypesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads the saved routes offered to the person. The caller has checked <c>documents.create</c>: without it this throws.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The routes.</returns>
    Task<IReadOnlyList<SavedRouteNameDto>> ListSavedRoutesAsync(CancellationToken cancellationToken);
}
