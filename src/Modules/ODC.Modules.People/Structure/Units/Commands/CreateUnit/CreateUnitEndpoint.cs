using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Commands.CreateUnit;

/// <summary>
/// <c>POST /api/v1/organization-units</c>.
/// </summary>
internal sealed class CreateUnitEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapPost(string.Empty, HandleAsync).RequirePermission(Permissions.Structure.Manage);

    /// <summary>
    /// Creates a unit.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        UnitFormDto unit,
        IRequestHandler<CreateUnitCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateUnitCommand(unit), cancellationToken)).ToCreated(static id => $"{ApiEndpoints.Base}/organization-units/{id}");
}
