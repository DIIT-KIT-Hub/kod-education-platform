using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnits;

/// <summary>
/// Filters, sorts and pages the units within the administration scope.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
/// <param name="accessScope">The administration scopes.</param>
internal sealed class ListUnitsHandler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope) : IRequestHandler<ListUnitsQuery, Result<PagedResult<UnitListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<UnitListItemDto>>> HandleAsync(ListUnitsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Structure.Manage, cancellationToken);
        var types = await catalog.GetUnitTypesAsync(cancellationToken);
        var units = db.OrganizationUnits.AsNoTracking();
        if (scope.Units is { } scoped)
        {
            var managed = scoped.ToList();
            units = units.Where(u => managed.Contains(u.Id));
        }

        if (request.TypeId is { } typeId)
        {
            units = units.Where(u => u.TypeId == typeId);
        }

        if (request.OrganizationId is { } organizationId)
        {
            var links = await db.OrganizationUnits.AsNoTracking().Select(static u => new { u.Id, u.ParentId }).ToListAsync(cancellationToken);
            var subtree = OrganizationTree.WithDescendants(links.Select(static l => (l.Id, l.ParentId)), [organizationId]).ToList();
            units = units.Where(u => subtree.Contains(u.Id));
        }

        if (request.Search is { } search)
        {
            var term = search;
            units = units.Where(u => u.Name.Contains(term) || u.Code.Contains(term));
        }

        units = (request.SortBy switch
        {
            "code" => units.OrderByDirection(static u => u.Code, request.IsDescending),
            "type" => units.OrderByDirection(RankOf(types.Values.OrderBy(static t => StoredText.Display(t.Name), StringComparer.CurrentCulture).Select(static t => t.Id).ToList()), request.IsDescending),
            "staff" => units.OrderByDirection(u => db.StaffPositions.Count(p => p.OrganizationUnitId == u.Id), request.IsDescending).ThenBy(static u => u.Name),
            "status" => units.OrderByDirection(static u => !u.IsActive, request.IsDescending).ThenBy(static u => u.Name),
            _ => units.OrderByDirection(static u => u.Name, request.IsDescending),
        }).ThenById();

        // The staff is counted for the page's rows only (unless the list is sorted by it).
        var page = await units.ToPagedResultAsync(
            rows => rows.Select(u => new
            {
                u.Id,
                u.Code,
                u.Name,
                u.TypeId,
                Parent = u.Parent != null ? u.Parent.Name : null,
                u.IsActive,
                StaffCount = db.StaffPositions.Count(p => p.OrganizationUnitId == u.Id),
            }),
            request,
            cancellationToken);
        return new PagedResult<UnitListItemDto>(
            [.. page.Items.Select(u => new UnitListItemDto(u.Id, u.Code, u.Name, CatalogUnitType.RefOf(types, u.TypeId), u.Parent, u.IsActive, u.StaffCount))],
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    /// <summary>
    /// Orders units by the place of their type in a list (the types live in the master database, so their names cannot
    /// be joined in the query).
    /// </summary>
    /// <param name="ordered">The type identifiers in the wanted order.</param>
    /// <returns>The key selector.</returns>
    private static Expression<Func<OrganizationUnit, int>> RankOf(List<Guid> ordered)
    {
        var unit = Expression.Parameter(typeof(OrganizationUnit), "u");
        var typeId = Expression.Property(unit, nameof(OrganizationUnit.TypeId));
        Expression rank = Expression.Constant(ordered.Count);
        for (var i = ordered.Count - 1; i >= 0; i--)
        {
            rank = Expression.Condition(Expression.Equal(typeId, Expression.Constant(ordered[i])), Expression.Constant(i), rank);
        }

        return Expression.Lambda<Func<OrganizationUnit, int>>(rank, unit);
    }
}
