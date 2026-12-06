using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;

/// <summary>
/// <c>POST /api/v1/unit-types</c>.
/// </summary>
internal sealed class CreateUnitTypeEndpoint : IEndpoint
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapPost(string.Empty, HandleAsync);

    /// <summary>
    /// Creates a unit type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        UnitTypeFormDto type,
        IRequestHandler<CreateUnitTypeCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateUnitTypeCommand(type), cancellationToken)).ToCreated(static id => $"{ApiEndpoints.Base}/unit-types/{id}");
}
