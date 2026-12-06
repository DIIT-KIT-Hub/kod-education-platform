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
public sealed class Workplaces(OrganizationRegistry registry, Memberships memberships)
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
