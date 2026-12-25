using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.RejectDocument;

/// <summary>
/// <c>POST /api/v1/documents/{id}/rejections</c>.
/// </summary>
internal sealed class RejectDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/rejections", HandleAsync)
            .RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal);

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
        return result.IsSuccess ? TypedResults.Created($"{ApiRoutes.Root}/documents/{id}") : result.Error.ToProblem();
    }
}
