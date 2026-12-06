using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Dtos;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Paging;

namespace ODC.Modules.People.Roles.Queries.ListRoles;

/// <summary>
/// Reads the page.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (positions with the role).</param>
internal sealed class ListRolesHandler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<ListRolesQuery, Result<PagedResult<RoleListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<RoleListItemDto>>> HandleAsync(ListRolesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var roles = db.Roles.AsNoTracking();
        if (request.Search is { } search)
        {
            var term = search;
            roles = roles.Where(r => r.Name.Contains(term) || r.Code.Contains(term));
        }

        roles = (request.SortBy switch
        {
            "code" => roles.OrderByDirection(static r => r.Code, request.IsDescending),
            "name" => roles.OrderByDirection(static r => r.Name, request.IsDescending),
            _ => roles.OrderByDescending(static r => r.IsSystem).ThenBy(static r => r.CreatedAt),
        }).ThenById();

        var page = await roles
            .Select(r => new RoleListItemDto(
                r.Id,
                r.Code,
                StoredText.Display(r.Name),
                StoredText.Display(r.Description),
                r.IsSystem,
                r.IsLeadership,
                r.Permissions.Count,
                0))
            .ToPagedResultAsync(request, cancellationToken);
        var ids = page.Items.Select(static r => r.Id).ToList();
        var positions = await across.ReadEveryAsync(
            organization => organization.StaffPositions.Where(p => ids.Contains(p.RoleId)).Select(static p => new { p.RoleId, p.UserId }).Distinct().ToListAsync(cancellationToken),
            cancellationToken);
        var holders = positions
            .SelectMany(static p => p.Value)
            .GroupBy(static p => p.RoleId)
            .ToDictionary(static g => g.Key, static g => g.Select(static p => p.UserId).Distinct().Count());
        return page with { Items = [.. page.Items.Select(r => r with { UserCount = holders.GetValueOrDefault(r.Id) })] };
    }
}
