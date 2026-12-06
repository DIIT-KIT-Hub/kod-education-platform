using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Dtos;
using ODC.Modules.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Commands.RejectDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/rejections</c>.
/// </summary>
internal sealed class RejectDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => DocumentService.MapDocuments(api).MapPost("{id:guid}/rejections", HandleAsync).RequirePermission(Permissions.Documents.Sign);

    /// <summary>
    /// Declines to sign the document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="rejection">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 on success.</returns>
    private static async Task<Results<Created, ProblemHttpResult>> HandleAsync(
        Guid id,
        RejectionRequestDto rejection,
        IRequestHandler<RejectDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new RejectDocumentCommand(id, rejection.Reason), cancellationToken);
        return result.IsSuccess ? TypedResults.Created($"{ApiEndpoints.Base}/documents/{id}") : result.Error.ToProblem();
    }
}
