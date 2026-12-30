using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Queries.GetRole;

/// <summary>
/// Reads the role.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (positions with the role).</param>
internal sealed class GetRoleHandler(MasterDbContext db, IAcrossOrganizations across) : IRequestHandler<GetRoleQuery, Result<RoleDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<RoleDetailsDto>> HandleAsync(GetRoleQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await db.Roles.AsNoTracking().Include(static r => r.Permissions).FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
        if (role is null)
        {
            return RoleRules.NotFound();
        }

        var users = (await across.ReadEveryAsync(organization => organization.StaffPositions.Where(p => p.RoleId == request.Id).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken), cancellationToken))
            .SelectMany(static p => p.Value)
            .Distinct()
            .Count();
        return new RoleDetailsDto(
            role.Id,
            role.Code,
            role.Name,
            role.Description,
            role.IsSystem,
            role.IsAdministrator,
            role.IsLeadership,
            [.. role.Permissions.Select(static p => p.ClaimValue!)],
            users,
            role.Revision);
    }
}
