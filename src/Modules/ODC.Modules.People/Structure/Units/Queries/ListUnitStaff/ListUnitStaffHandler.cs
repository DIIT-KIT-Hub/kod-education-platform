using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Queries.ListUnitStaff;

/// <summary>
/// Reads the page.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (roles).</param>
internal sealed class ListUnitStaffHandler(OrganizationDbContext db, Catalog catalog) : IRequestHandler<ListUnitStaffQuery, Result<PagedResult<UnitStaffItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<UnitStaffItemDto>>> HandleAsync(ListUnitStaffQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A unit of another organization is not in this database: the same answer as for one that never existed.
        if (!await db.OrganizationUnits.AnyAsync(u => u.Id == request.UnitId, cancellationToken))
        {
            return UnitTree.NotFound();
        }

        var roles = await catalog.GetRolesAsync(cancellationToken);
        var leaders = roles.Values.Where(static r => r.IsLeadership).Select(static r => r.Id).ToList();
        var positions = db.StaffPositions.AsNoTracking().Where(p => p.OrganizationUnitId == request.UnitId && p.Member!.IsActive);
        foreach (var word in SearchPattern.WordsOf(request.Paging.Search ?? string.Empty))
        {
            positions = positions.Where(p => p.Member!.LastName.Contains(word) || p.Member.FirstName.Contains(word) || (p.Member.MiddleName != null && p.Member.MiddleName.Contains(word)));
        }

        // Without an order the leaders come first. A person without a phone comes last either way.
        var descending = request.Paging.IsDescending;
        var ordered = request.Paging.SortBy switch
        {
            "name" => descending
                ? positions.OrderByDescending(static p => p.Member!.LastName).ThenByDescending(static p => p.Member!.FirstName)
                : positions.OrderBy(static p => p.Member!.LastName).ThenBy(static p => p.Member!.FirstName),
            "position" => ByName(positions.OrderByDirection(PositionTitles.Shown(roles), descending)),
            "email" => positions.OrderByDirection(static p => p.Member!.Email, descending),
            "phone" => ByName(descending
                ? positions.OrderBy(static p => p.Member!.PhoneNumber == null).ThenByDescending(static p => p.Member!.PhoneNumber)
                : positions.OrderBy(static p => p.Member!.PhoneNumber)),
            _ => ByName(positions.OrderByDescending(p => leaders.Contains(p.RoleId))),
        };

        var page = await ordered
            .ThenBy(static p => p.Id)
            .Select(static p => new
            {
                p.UserId,
                Name = p.Member!.LastName + " " + p.Member.FirstName + (p.Member.MiddleName != null ? " " + p.Member.MiddleName : string.Empty),
                p.Title,
                p.RoleId,
                p.Member.Email,
                p.Member.PhoneNumber,
                p.IsPrimary,
                p.Member.PhotoId,
            })
            .ToPagedResultAsync(request.Paging, cancellationToken);
        return new PagedResult<UnitStaffItemDto>(
            [
                .. page.Items.Select(p => new UnitStaffItemDto(
                    p.UserId,
                    p.Name,
                    StoredText.PositionTitle(p.Title, roles.GetValueOrDefault(p.RoleId)?.Name) ?? string.Empty,
                    p.Email,
                    p.PhoneNumber,
                    p.IsPrimary,
                    roles.GetValueOrDefault(p.RoleId)?.IsLeadership ?? false,
                    p.PhotoId)),
            ],
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    /// <summary>
    /// Puts the people an order leaves equal in the order of their names.
    /// </summary>
    /// <param name="ordered">The ordered positions.</param>
    /// <returns>The positions.</returns>
    private static IOrderedQueryable<StaffPosition> ByName(IOrderedQueryable<StaffPosition> ordered)
        => ordered.ThenBy(static p => p.Member!.LastName).ThenBy(static p => p.Member!.FirstName);
}
