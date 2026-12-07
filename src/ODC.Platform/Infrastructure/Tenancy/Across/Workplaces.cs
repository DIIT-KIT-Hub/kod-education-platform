using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// The organizations a person may open and why: the ones they work in (their memberships, the default one first), the
/// ones they take part in as a guest (<see cref="Participation"/>) and, for a platform administrator, every other
/// active organization.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="memberships">The memberships and participations of people.</param>
/// <param name="master">The master database (the memberships and participations of many people at once).</param>
public sealed class Workplaces(OrganizationRegistry registry, Memberships memberships, MasterDbContext master)
{
    /// <summary>
    /// The organizations of a person.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="platform">Whether every organization counts (a platform administrator choosing where to go); the
    /// lists that gather a person's own work pass <see langword="false"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations: memberships first (the default one first), then the rest by name.</returns>
    public async Task<IReadOnlyList<Workplace>> GetWorkplacesAsync(Guid userId, bool platform, CancellationToken cancellationToken)
    {
        var all = await registry.GetAllAsync(cancellationToken);
        var mine = await memberships.GetMembershipsAsync(userId, cancellationToken);
        var guest = await memberships.GetParticipationsAsync(userId, cancellationToken);
        return Arrange(all, mine, guest, platform);
    }

    /// <summary>
    /// The organizations of many people's own work at once (two reads of the master database, whatever their number):
    /// the memberships (the default one first), then the organizations they take part in.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations of each person (a person without any is left out).</returns>
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Organization>>> GetWorkplacesOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<Organization>>();
        }

        var ids = userIds.Distinct().ToList();
        var all = await registry.GetAllAsync(cancellationToken);
        var mine = (await master.Memberships.AsNoTracking()
                .Where(m => ids.Contains(m.UserId))
                .OrderBy(static m => m.CreatedAt)
                .Select(static m => new { m.UserId, m.OrganizationId })
                .ToListAsync(cancellationToken))
            .ToLookup(static m => m.UserId, static m => m.OrganizationId);
        var guest = (await master.Participations.AsNoTracking()
                .Where(p => ids.Contains(p.UserId))
                .Select(static p => new { p.UserId, p.OrganizationId })
                .ToListAsync(cancellationToken))
            .ToLookup(static p => p.UserId, static p => p.OrganizationId);
        var result = new Dictionary<Guid, IReadOnlyList<Organization>>();
        foreach (var id in ids)
        {
            var places = Arrange(all, [.. mine[id]], [.. guest[id]], platform: false);
            if (places.Count > 0)
            {
                result[id] = [.. places.Select(static p => p.Organization)];
            }
        }

        return result;
    }

    /// <summary>
    /// Orders the organizations of a person: the active memberships in their order, then the others by name — those
    /// they take part in, and every other one for a platform administrator choosing where to go.
    /// </summary>
    /// <param name="all">Every organization.</param>
    /// <param name="mine">The person's memberships, the default one first.</param>
    /// <param name="guest">The organizations they take part in.</param>
    /// <param name="platform">Whether every organization counts.</param>
    /// <returns>The organizations.</returns>
    private static List<Workplace> Arrange(IReadOnlyList<Organization> all, List<Guid> mine, List<Guid> guest, bool platform)
    {
        var result = new List<Workplace>();
        foreach (var id in mine)
        {
            if (all.FirstOrDefault(o => o.Id == id) is { IsActive: true } organization)
            {
                result.Add(new Workplace(organization, OrganizationAccess.Member));
            }
        }

        foreach (var organization in all.Where(o => o.IsActive && !mine.Contains(o.Id)).OrderBy(static o => o.Name, StringComparer.CurrentCulture))
        {
            if (guest.Contains(organization.Id))
            {
                result.Add(new Workplace(organization, OrganizationAccess.Guest));
            }
            else if (platform)
            {
                result.Add(new Workplace(organization, OrganizationAccess.Platform));
            }
        }

        return result;
    }
}
