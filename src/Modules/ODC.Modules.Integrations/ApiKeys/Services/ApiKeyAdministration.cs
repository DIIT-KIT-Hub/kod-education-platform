using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The keys an administrator of people sees and may revoke: those that work in this organization and belong to somebody with
/// a position among the units they administer. Revoking takes power away only, so the owner may hold more than they do.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="db">The organization's database.</param>
/// <param name="scope">What the administrator administers.</param>
/// <param name="organization">The organization of the request.</param>
internal sealed class ApiKeyAdministration(MasterDbContext master, OrganizationDbContext db, IAccessScope scope, OrganizationContext organization)
{
    /// <summary>
    /// Finds the keys the administrator sees.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys.</returns>
    public async Task<IQueryable<ApiKey>> FindAsync(CancellationToken cancellationToken)
    {
        var here = organization.Require().Id;
        var keys = master.ApiKeys.Where(k => k.OrganizationId == here);
        var administered = await scope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        if (administered.Units is not { } units)
        {
            return keys;
        }

        // The databases cannot be joined: the owners first, then which of them work in the administered units.
        var owners = await keys.Select(static k => k.UserId).Distinct().ToListAsync(cancellationToken);
        var people = await db.StaffPositions.AsNoTracking()
            .Where(p => owners.Contains(p.UserId) && units.Contains(p.OrganizationUnitId))
            .Select(static p => p.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return keys.Where(k => people.Contains(k.UserId));
    }
}
