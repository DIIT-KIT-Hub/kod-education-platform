using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;

/// <summary>
/// <c>PUT /api/v1/unit-types/{id}</c>.
/// </summary>
internal sealed class UpdateUnitTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapPut("{id:guid}", HandleAsync);

    /// <summary>
    /// Replaces a unit type.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="type">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UnitTypeFormDto type,
        IRequestHandler<UpdateUnitTypeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUnitTypeCommand(id, type), cancellationToken)).ToNoContent();
}
