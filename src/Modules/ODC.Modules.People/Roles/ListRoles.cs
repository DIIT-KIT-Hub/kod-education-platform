using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Roles;

/// <summary>
/// Lists the roles with the number of permissions and holders.
/// </summary>
public static class ListRoles
{
    /// <summary>
    /// The search, sorting and paging.
    /// </summary>
    [RequirePermission(Permissions.Roles.Manage)]
    public sealed record Query : PageRequest, IQuery<Result<PagedResult<RoleListItem>>>;

    /// <summary>
    /// Reads the page.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="across">Reads every organization (positions with the role).</param>
    internal sealed class Handler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<Query, Result<PagedResult<RoleListItem>>>
    {
        /// <inheritdoc />
        public async Task<Result<PagedResult<RoleListItem>>> HandleAsync(Query request, CancellationToken cancellationToken)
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
                .Select(r => new RoleListItem(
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
            var positions = await across.EveryAsync(
                organization => organization.StaffPositions.Where(p => ids.Contains(p.RoleId)).Select(static p => new { p.RoleId, p.UserId }).Distinct().ToListAsync(cancellationToken),
                cancellationToken);
            var holders = positions
                .SelectMany(static p => p.Value)
                .GroupBy(static p => p.RoleId)
                .ToDictionary(static g => g.Key, static g => g.Select(static p => p.UserId).Distinct().Count());
            return page with { Items = [.. page.Items.Select(r => r with { UserCount = holders.GetValueOrDefault(r.Id) })] };
        }
    }

    /// <summary>
    /// <c>GET /api/v1/roles</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapRoles().MapGet(string.Empty, HandleAsync);

        /// <summary>
        /// Lists roles.
        /// </summary>
        /// <param name="query">The search, sorting and paging.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The page.</returns>
        private static async Task<Results<Ok<PagedResult<RoleListItem>>, ProblemHttpResult>> HandleAsync(
            [AsParameters] Query query,
            IRequestHandler<Query, Result<PagedResult<RoleListItem>>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(query, cancellationToken)).ToOk();
    }
}
