using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Announces the people whose membership the server itself ended (a start or a resume bringing the memberships in line
/// with the positions): a <see cref="LeftOrganization"/> in the organization's outbox, so what they took part in as
/// members lets them go as after a change of their positions (review R2-N04). The dispatcher delivers it.
/// </summary>
internal static class Departures
{
    /// <summary>
    /// Writes the events of the people who left.
    /// </summary>
    /// <param name="scopes">Runs work in the organization.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="left">The people whose membership ended.</param>
    /// <param name="time">The clock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static Task AnnounceAsync(OrganizationScopes scopes, Organization organization, IReadOnlyCollection<Guid> left, TimeProvider time, CancellationToken cancellationToken)
    {
        if (left.Count == 0)
        {
            return Task.CompletedTask;
        }

        return scopes.RunAsync(organization, async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            var now = time.GetUtcNow();
            foreach (var userId in left)
            {
                db.Add(IntegrationEvents.ToMessage(new LeftOrganization(userId), now));
            }

            await db.SaveChangesAsync(cancellationToken);
        });
    }
}
