using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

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

        // The holders of the roles are counted for the page's rows only, unless the list is sorted by them.
        Dictionary<Guid, int>? holders = null;
        if (request.SortBy == "users")
        {
            holders = await CountHoldersAsync(await roles.Select(static r => r.Id).ToListAsync(cancellationToken), cancellationToken);
        }

        roles = (request.SortBy switch
        {
            "code" => roles.OrderByDirection(static r => r.Code, request.IsDescending),
            "name" => roles.OrderByDirection(static r => r.Name, request.IsDescending),
            "kind" => roles.OrderByDirection(static r => (r.IsSystem ? 0 : 2) + (r.IsLeadership ? 1 : 0), request.IsDescending).ThenBy(static r => r.Name),
            "permissions" => roles.OrderByDirection(static r => r.Permissions.Count, request.IsDescending).ThenBy(static r => r.Name),
            "users" => roles.OrderByDirection(CountOf(holders ?? []), request.IsDescending).ThenBy(static r => r.Name),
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
        holders ??= await CountHoldersAsync([.. page.Items.Select(static r => r.Id)], cancellationToken);
        return page with { Items = [.. page.Items.Select(r => r with { UserCount = holders.GetValueOrDefault(r.Id) })] };
    }

    /// <summary>
    /// The number of a role's holders as something the query sorts by: the positions live in the organizations' databases,
    /// so the counts read there are written into it.
    /// </summary>
    /// <param name="holders">The number of the holders by role; a role left out has none.</param>
    /// <returns>The key selector.</returns>
    private static Expression<Func<Role, int>> CountOf(Dictionary<Guid, int> holders)
    {
        var role = Expression.Parameter(typeof(Role), "r");
        var id = Expression.Property(role, nameof(Role.Id));
        Expression count = Expression.Constant(0);
        foreach (var (roleId, number) in holders)
        {
            count = Expression.Condition(Expression.Equal(id, Expression.Constant(roleId)), Expression.Constant(number), count);
        }

        return Expression.Lambda<Func<Role, int>>(count, role);
    }

    /// <summary>
    /// Counts the people who hold roles, everybody once, in every organization that answers.
    /// </summary>
    /// <param name="ids">The roles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The numbers by role; a role nobody holds is left out.</returns>
    private async Task<Dictionary<Guid, int>> CountHoldersAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        var positions = await across.ReadEveryAsync(
            organization => organization.StaffPositions.Where(p => ids.Contains(p.RoleId)).Select(static p => new { p.RoleId, p.UserId }).Distinct().ToListAsync(cancellationToken),
            cancellationToken);
        return positions
            .SelectMany(static p => p.Value)
            .GroupBy(static p => p.RoleId)
            .ToDictionary(static g => g.Key, static g => g.Select(static p => p.UserId).Distinct().Count());
    }
}
