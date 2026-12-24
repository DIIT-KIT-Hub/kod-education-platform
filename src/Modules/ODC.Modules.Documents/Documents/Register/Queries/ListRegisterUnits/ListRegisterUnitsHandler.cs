using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Register.Queries.ListRegisterUnits;

/// <summary>
/// Collects the units.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ListRegisterUnitsHandler(OrganizationDbContext db, Catalog catalog, DocumentVisibility visibility)
    : IRequestHandler<ListRegisterUnitsQuery, IReadOnlyList<UnitOptionDto>>
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UnitOptionDto>> HandleAsync(ListRegisterUnitsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (visibility.IsGuest)
        {
            return [];
        }

        var documents = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var filed = await documents
            .Select(d => withheld.Contains(d.Id) ? d.SentVersion!.OrganizationUnitId : d.OrganizationUnitId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var organizationTypes = await catalog.GetOrganizationTypeIdsAsync(cancellationToken);
        var units = await db.OrganizationUnits
            .AsNoTracking()
            .Select(u => new { u.Id, u.ParentId, u.Name, u.Code, IsOrganization = organizationTypes.Contains(u.TypeId), u.SortOrder })
            .ToListAsync(cancellationToken);
        var parents = units.ToDictionary(static u => u.Id, static u => u.ParentId);
        var offered = filed.SelectMany(id => OrganizationTree.PathTo(parents, id)).ToHashSet();

        var children = units.Where(u => offered.Contains(u.Id)).ToLookup(static u => u.ParentId);
        var result = new List<UnitOptionDto>(offered.Count);
        void Walk(Guid? parentId, int depth)
        {
            foreach (var unit in children[parentId].OrderBy(static u => u.SortOrder).ThenBy(static u => u.Name, StringComparer.CurrentCulture))
            {
                result.Add(new UnitOptionDto(unit.Id, unit.Name, unit.Code, unit.IsOrganization, depth));
                Walk(unit.Id, depth + 1);
            }
        }

        Walk(null, 0);
        return result;
    }
}
