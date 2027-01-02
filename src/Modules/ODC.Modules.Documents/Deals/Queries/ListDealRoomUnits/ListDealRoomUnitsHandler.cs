using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Deals.Queries.ListDealRoomUnits;

/// <summary>
/// Lists the units whose deals the user keeps, which is where a new room may be opened.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the rooms.</param>
/// <param name="catalog">The shared catalogs (which types are organizations).</param>
internal sealed class ListDealRoomUnitsHandler(OrganizationDbContext db, DealRoomDesk desk, Catalog catalog) : IRequestHandler<ListDealRoomUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListDealRoomUnitsQuery request, CancellationToken cancellationToken)
    {
        var scope = await desk.GetKeptScopeAsync(cancellationToken);
        if (scope.Units is { Count: 0 })
        {
            return [];
        }

        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var units = await db.OrganizationUnits
            .AsNoTracking()
            .Where(static u => u.IsActive)
            .Select(u => new { u.Id, u.ParentId, u.Name, u.Code, IsOrganization = organizationTypes.Contains(u.TypeId), u.SortOrder })
            .ToListAsync(cancellationToken);
        var children = units.ToLookup(static u => u.ParentId);
        var result = new List<UnitOptionDto>(units.Count);
        void Walk(Guid? parentId, int depth)
        {
            foreach (var unit in children[parentId].OrderBy(static u => u.SortOrder).ThenBy(static u => u.Name, StringComparer.CurrentCulture))
            {
                if (scope.Contains(unit.Id))
                {
                    result.Add(new UnitOptionDto(unit.Id, unit.Name, unit.Code, unit.IsOrganization, depth));
                }

                Walk(unit.Id, depth + 1);
            }
        }

        Walk(null, 0);
        return result;
    }
}
