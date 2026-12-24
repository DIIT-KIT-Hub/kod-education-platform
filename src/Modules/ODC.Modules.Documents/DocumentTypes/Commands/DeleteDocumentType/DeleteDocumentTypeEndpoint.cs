using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;

/// <summary>
/// <c>DELETE /api/v1/document-types/{id}</c>.
/// </summary>
internal sealed class DeleteDocumentTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Documents.ManageTypes)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentTypes);

    /// <summary>
    /// Deletes a type of documents: not a built-in one, nor one documents have (409 <c>document_type_in_use</c>).
    /// </summary>
    /// <param name="id">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<DeleteDocumentTypeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteDocumentTypeCommand(id), cancellationToken)).ToNoContent();
}
