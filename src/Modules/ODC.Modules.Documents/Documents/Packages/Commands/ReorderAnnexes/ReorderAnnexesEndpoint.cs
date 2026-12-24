using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;

/// <summary>
/// <c>PUT /api/v1/documents/{id}/annexes/order</c>.
/// </summary>
internal sealed class ReorderAnnexesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/annexes/order", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DocumentCardRateLimitPolicies.DocumentAnnexes);

    /// <summary>
    /// Puts the annexes in another order (author only). Their numbers stay.
    /// </summary>
    /// <param name="id">The main document.</param>
    /// <param name="body">Every annex, in the new order.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AnnexOrderRequestDto body,
        IRequestHandler<ReorderAnnexesCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ReorderAnnexesCommand(id, body.AnnexIds), cancellationToken)).ToNoContent();
}
