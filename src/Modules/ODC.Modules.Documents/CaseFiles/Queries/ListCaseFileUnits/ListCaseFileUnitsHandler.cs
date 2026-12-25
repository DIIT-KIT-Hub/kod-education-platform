using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileUnits;

/// <summary>
/// Walks the structure and keeps the units <see cref="CaseFileDesk.CheckUnitAsync"/> accepts.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="catalog">The types of units.</param>
internal sealed class ListCaseFileUnitsHandler(OrganizationDbContext db, CaseFileDesk desk, Catalog catalog)
    : IRequestHandler<ListCaseFileUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListCaseFileUnitsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await desk.GetKeepScopeAsync(cancellationToken);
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
