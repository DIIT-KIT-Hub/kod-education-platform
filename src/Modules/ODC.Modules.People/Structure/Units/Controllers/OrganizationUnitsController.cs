using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using ODC.Modules.People.Contracts.Queries;
using ODC.Modules.People.Structure.Units.Commands.CreateUnit;
using ODC.Modules.People.Structure.Units.Commands.UpdateUnit;
using ODC.Modules.People.Structure.Units.Dtos;
using ODC.Modules.People.Structure.Units.Queries.GetUnit;
using ODC.Modules.People.Structure.Units.Queries.GetUnitTree;
using ODC.Modules.People.Structure.Units.Queries.ListUnits;
using ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units.Controllers;

/// <summary>
/// The structure of the organization: the tree of units and the people in them.
/// </summary>
[Route("api/v1/organization-units")]
[RequirePermission(Permissions.Structure.View)]
internal sealed class OrganizationUnitsController : ApiControllerBase
{
    /// <summary>
    /// Gets the organization tree.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="includeInactive">Whether inactive units are included.</param>
    /// <returns>The top-level organizations with their subtrees.</returns>
    [HttpGet]
    public async Task<Results<Ok<IReadOnlyList<UnitTreeNodeDto>>, ProblemHttpResult>> GetUnitTreeAsync(
        IRequestHandler<GetUnitTreeQuery, Result<IReadOnlyList<UnitTreeNodeDto>>> handler,
        CancellationToken cancellationToken,
        bool includeInactive = false)
        => (await handler.HandleAsync(new GetUnitTreeQuery(includeInactive), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the units for management: search, type and organization filters, sorting and paging.
    /// </summary>
    /// <param name="query">The filters and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet("list")]
    [RequirePermission(Permissions.Structure.Manage)]
    public async Task<Results<Ok<PagedResult<UnitListItemDto>>, ProblemHttpResult>> ListUnitsAsync(
        [FromQuery] ListUnitsQuery query,
        IRequestHandler<ListUnitsQuery, Result<PagedResult<UnitListItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(query, cancellationToken)).ToOk();

    /// <summary>
    /// Lists the units whose structure the user manages, in tree order (parents for new units, organization filters).
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units.</returns>
    [HttpGet("options")]
    [RequirePermission(Permissions.Structure.Manage)]
    public async Task<Ok<IReadOnlyList<UnitOptionDto>>> ListUnitOptionsAsync(
        IRequestHandler<ListUnitOptionsQuery, IReadOnlyList<UnitOptionDto>> handler,
        CancellationToken cancellationToken)
        => TypedResults.Ok(await handler.HandleAsync(new ListUnitOptionsQuery(Permissions.Structure.Manage), cancellationToken));

    /// <summary>
    /// Gets a unit.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The unit.</returns>
    [HttpGet("{id:guid}")]
    public async Task<Results<Ok<UnitDetailsDto>, ProblemHttpResult>> GetUnitAsync(
        Guid id,
        IRequestHandler<GetUnitQuery, Result<UnitDetailsDto>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new GetUnitQuery(id), cancellationToken)).ToOk();

    /// <summary>
    /// Lists the staff of a unit.
    /// </summary>
    /// <param name="id">The unit.</param>
    /// <param name="paging">The search and paging.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    [HttpGet("{id:guid}/staff")]
    public async Task<Results<Ok<PagedResult<UnitStaffItemDto>>, ProblemHttpResult>> ListUnitStaffAsync(
        Guid id,
        [FromQuery] PageRequest paging,
        IRequestHandler<ListUnitStaffQuery, Result<PagedResult<UnitStaffItemDto>>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ListUnitStaffQuery(id, paging), cancellationToken)).ToOk();

    /// <summary>
    /// Creates a unit. A unit at the top level is a new organization: it is registered and created in the background,
    /// so the answer is 202 with the address of the organization, whose state and step show the progress.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier, or 202 for a new organization.</returns>
    [HttpPost]
    [RequirePermission(Permissions.Structure.Manage)]
    public async Task<Results<Created<CreatedIdDto>, Accepted<CreatedIdDto>, ProblemHttpResult>> CreateUnitAsync(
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
            return TypedResults.Accepted($"{ApiRoutes.Root}/organizations/{unit.Code.Trim().ToUpperInvariant()}", new CreatedIdDto(result.Value));
        }

        return TypedResults.Created($"{ApiRoutes.Root}/organization-units/{result.Value}", new CreatedIdDto(result.Value));
    }

    /// <summary>
    /// Replaces a unit.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="unit">The unit.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.Structure.Manage)]
    public async Task<Results<NoContent, ProblemHttpResult>> UpdateUnitAsync(
        Guid id,
        UnitFormDto unit,
        IRequestHandler<UpdateUnitCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateUnitCommand(id, unit), cancellationToken)).ToNoContent();
}
