using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Ends the memberships the positions of an organization no longer hold (a start or a resume bringing the memberships
/// in line with the positions), announcing each departure first: a <see cref="LeftOrganization"/> in the organization's
/// outbox and the moment on the member's copy (<see cref="Member.LeftAt"/>) in one save of the organization's database,
/// and only then the membership of the master database (reviews R2-N04, R5-T03). A failure in between leaves a
/// membership the next start ends and announces again (the reactions bear a second delivery), never an ended
/// membership nobody announced. The dispatcher delivers the events.
/// </summary>
internal static class Departures
{
    /// <summary>
    /// Brings the memberships of an organization in line with the positions of its database.
    /// </summary>
    /// <param name="scopes">Runs work in the organization.</param>
    /// <param name="memberships">The memberships of the master database.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="time">The clock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many memberships were added and how many ended.</returns>
    public static async Task<(int Added, int Left)> ReconcileAsync(OrganizationScopes scopes, Memberships memberships, Organization organization, TimeProvider time, CancellationToken cancellationToken)
    {
        var positioned = await scopes.RunAsync(organization, services => services.GetRequiredService<OrganizationDbContext>().StaffPositions
            .Select(static p => p.UserId)
            .Distinct()
            .ToListAsync(cancellationToken));
        var (added, left) = await memberships.ReconcileAsync(
            organization.Id,
            positioned,
            leaving => AnnounceAsync(scopes, organization, leaving, time, cancellationToken),
            cancellationToken);
        return (added, left.Count);
    }

    /// <summary>
    /// Announces the departures of people whose membership is about to end: those of them who hold no position in the
    /// organization (read again in the same unit of work, so a position given back meanwhile keeps the person) get
    /// their moment of leaving and an event in the outbox, both in one save.
    /// </summary>
    /// <param name="scopes">Runs work in the organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="leaving">The people whose membership the positions no longer hold.</param>
    /// <param name="time">The clock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people announced (only their memberships end).</returns>
    public static Task<IReadOnlyCollection<Guid>> AnnounceAsync(OrganizationScopes scopes, Organization organization, IReadOnlyCollection<Guid> leaving, TimeProvider time, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(leaving);
        if (leaving.Count == 0)
        {
            return Task.FromResult<IReadOnlyCollection<Guid>>([]);
        }

        return scopes.RunAsync<IReadOnlyCollection<Guid>>(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            var ids = leaving.ToList();
            var placed = await db.StaffPositions.Where(p => ids.Contains(p.UserId)).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken);
            var left = ids.Except(placed).ToList();
            if (left.Count == 0)
            {
                return [];
            }

            var now = time.GetUtcNow();
            foreach (var member in await db.Members.Where(m => left.Contains(m.Id)).ToListAsync(cancellationToken))
            {
                member.Leave(now);
            }

            foreach (var userId in left)
            {
                db.Add(IntegrationEvents.ToMessage(new LeftOrganization(userId), now));
            }

            await db.SaveChangesAsync(cancellationToken);
            return left;
        });
    }
}
