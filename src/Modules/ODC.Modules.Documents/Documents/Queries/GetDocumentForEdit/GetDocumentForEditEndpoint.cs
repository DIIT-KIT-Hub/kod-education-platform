using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// <c>GET /api/v1/documents/{id}/edit</c>, <c>…/author-units</c> and <c>…/signers</c>.
/// </summary>
internal sealed class GetDocumentForEditEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api)
    {
        var documents = DocumentService.MapDocuments(api);
        documents.MapGet("{id:guid}/edit", HandleAsync).RequirePermission(Permissions.Documents.Create);
        documents.MapGet("author-units", ListAuthorUnitsAsync).RequirePermission(Permissions.Documents.Create);
        documents.MapGet("signers", ListSignersAsync).RequirePermission(Permissions.Documents.Create).RequireRateLimiting(ExternalParticipants.SearchLimit);
    }

    /// <summary>
    /// Gets a document as the editor shows it: details, route and the signers whose signatures are on the current file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The editor's data.</returns>
    private static async Task<Results<Ok<DocumentEditModelDto>, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<GetDocumentForEditQuery, Result<DocumentEditModelDto>> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetDocumentForEditQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Gets the units the user may register documents in.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    private static async Task<Ok<IReadOnlyList<UnitOptionDto>>> ListAuthorUnitsAsync(IRequestHandler<ListAuthorUnitsQuery, IReadOnlyList<UnitOptionDto>> handler, CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListAuthorUnitsQuery(), cancellationToken));

    /// <summary>
    /// Finds active users to add to a signing route.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="term">The search text.</param>
    /// <returns>The people.</returns>
    private static async Task<Ok<IReadOnlyList<UserLookupItemDto>>> ListSignersAsync(
        IRequestHandler<ListSignerOptionsQuery, IReadOnlyList<UserLookupItemDto>> handler,
        CancellationToken cancellationToken,
        string? term = null)
        => TypedResults.Ok(await handler.HandleAsync(new ListSignerOptionsQuery(term ?? string.Empty), cancellationToken));
}
