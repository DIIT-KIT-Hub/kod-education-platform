using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Organizations.Commands.CancelOrganizationDeletion;

/// <summary>
/// <c>POST /api/v1/organizations/{id}/cancel-deletion</c>.
/// </summary>
internal sealed class CancelOrganizationDeletionEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/cancel-deletion", HandleAsync);

    /// <summary>
    /// Cancels the deletion of an organization that is not carried out yet.
    /// </summary>
    /// <param name="id">The organization.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        IRequestHandler<CancelOrganizationDeletionCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CancelOrganizationDeletionCommand(id), cancellationToken)).ToNoContent();
}
