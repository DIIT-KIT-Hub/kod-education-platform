using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;

/// <summary>
/// <c>POST /api/v1/documents/{id}/legal-holds</c>.
/// </summary>
internal sealed class PlaceDocumentHoldEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/legal-holds", HandleAsync)
            .RequirePermission(Permissions.Documents.Destroy)
            .RequireRateLimiting(CaseFileRateLimitPolicies.CaseFiles);

    /// <summary>
    /// Places a legal hold on a finished document: no act destroys its case until the hold is lifted.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        LegalHoldRequestDto body,
        IRequestHandler<PlaceDocumentHoldCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new PlaceDocumentHoldCommand(id, body.Reason), cancellationToken)).ToNoContent();
}
