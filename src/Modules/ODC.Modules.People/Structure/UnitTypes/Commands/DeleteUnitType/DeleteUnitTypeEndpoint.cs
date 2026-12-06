using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;

/// <summary>
/// <c>DELETE /api/v1/unit-types/{id}</c>.
/// </summary>
internal sealed class DeleteUnitTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapDelete("{id:guid}", HandleAsync);

    /// <summary>
    /// Deletes a unit type that no unit uses.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<DeleteUnitTypeCommand, Result> handler, CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteUnitTypeCommand(id), cancellationToken)).ToNoContent();
}
