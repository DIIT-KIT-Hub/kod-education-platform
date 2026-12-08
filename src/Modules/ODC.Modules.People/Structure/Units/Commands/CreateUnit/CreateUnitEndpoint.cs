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
    /// Creates a unit. A unit at the top level is a new organization: it is registered and created in the background,
    /// so the answer is 202 with the address of the organization, whose state and step show the progress.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier, or 202 for a new organization.</returns>
    private static async Task<Results<Created<CreatedIdDto>, Accepted<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        UnitFormDto unit,
        IRequestHandler<CreateUnitCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new CreateUnitCommand(unit), cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error.ToProblem();
        }

        if (unit.ParentId is null)
        {
            return TypedResults.Accepted($"{ApiEndpoints.Base}/organizations/{unit.Code.Trim().ToUpperInvariant()}", new CreatedIdDto(result.Value));
        }

        return TypedResults.Created($"{ApiEndpoints.Base}/organization-units/{result.Value}", new CreatedIdDto(result.Value));
    }
}
