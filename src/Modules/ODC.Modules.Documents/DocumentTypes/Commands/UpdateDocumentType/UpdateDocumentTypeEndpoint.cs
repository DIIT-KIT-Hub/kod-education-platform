using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;

/// <summary>
/// <c>PUT /api/v1/document-types/{id}</c>.
/// </summary>
internal sealed class UpdateDocumentTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentTypes);

    /// <summary>
    /// Changes a type of documents. Its code never changes, a built-in one keeps its name too (409 <c>concurrency</c> for another revision).
    /// </summary>
    /// <param name="id">The type.</param>
    /// <param name="body">The type as it becomes.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateDocumentTypeRequestDto body,
        IRequestHandler<UpdateDocumentTypeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateDocumentTypeCommand(id, body.Name, body.ToSettings(), body.Revision), cancellationToken)).ToNoContent();
}
