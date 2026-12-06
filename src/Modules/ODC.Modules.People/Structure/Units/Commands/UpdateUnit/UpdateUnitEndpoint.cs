using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Commands.UpdateUnit;

/// <summary>
/// <c>PUT /api/v1/organization-units/{id}</c>.
/// </summary>
internal sealed class UpdateUnitEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapPut("{id:guid}", HandleAsync).RequirePermission(Permissions.Structure.Manage);

    /// <summary>
    /// Replaces a unit.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UnitFormDto unit,
        IRequestHandler<UpdateUnitCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUnitCommand(id, unit), cancellationToken)).ToNoContent();
}
