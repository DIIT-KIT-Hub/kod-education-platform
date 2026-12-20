using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.People.Structure.UnitTypes.Commands.CreateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;
using ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Queries.GetUnitType;
using ODC.Modules.People.Structure.UnitTypes.Queries.ListUnitTypes;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes.Controllers;

/// <summary>
/// The types of units every organization shares.
/// </summary>
[Route("api/v1/unit-types")]
[RequirePermission(Permissions.Structure.Manage)]
internal sealed class UnitTypesController : ApiControllerBase
{
    /// <summary>
    /// Lists the unit types with their usage.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types in display order.</returns>
    [HttpGet]
    public async Task<Results<Ok<IReadOnlyList<UnitTypeItemDto>>, ProblemHttpResult>> ListUnitTypesAsync(
        IRequestHandler<ListUnitTypesQuery, Result<IReadOnlyList<UnitTypeItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUnitTypesQuery(), cancellationToken)).ToOk();

    /// <summary>
    /// Gets a unit type.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<UnitTypeItemDto>, ProblemHttpResult>> GetUnitTypeAsync(
        Guid id,
        IRequestHandler<GetUnitTypeQuery, Result<UnitTypeItemDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUnitTypeQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Creates a unit type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    [HttpPost]
    public async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> CreateUnitTypeAsync(
        UnitTypeFormDto type,
        IRequestHandler<CreateUnitTypeCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateUnitTypeCommand(type), cancellationToken)).ToCreated(static id => $"{ApiRoutes.Root}/unit-types/{id}");

    /// <summary>
    /// Replaces a unit type.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="type">The type.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateUnitTypeAsync(
        Guid id,
        UnitTypeFormDto type,
        IRequestHandler<UpdateUnitTypeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUnitTypeCommand(id, type), cancellationToken)).ToNoContent();

    /// <summary>
    /// Deletes a unit type that no unit uses.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpDelete("{id:guid}")]
    public async Task<Results<NoContent, ProblemHttpResult>> DeleteUnitTypeAsync(
        Guid id,
        IRequestHandler<DeleteUnitTypeCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeleteUnitTypeCommand(id), cancellationToken)).ToNoContent();
}
