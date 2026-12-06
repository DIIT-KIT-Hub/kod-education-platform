using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.DeleteRole;

/// <summary>
/// <c>DELETE /api/v1/roles/{id}</c>.
/// </summary>
internal sealed class DeleteRoleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a custom role that nobody holds.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteRoleCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteRoleCommand(id), cancellationToken)).ToNoContent();
}
