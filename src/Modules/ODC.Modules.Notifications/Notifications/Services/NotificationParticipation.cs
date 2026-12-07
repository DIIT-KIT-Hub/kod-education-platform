using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// The recipients of the organization's notifications: their notifications are read there as long as any are left
/// (known there, no admission).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class NotificationParticipation(OrganizationDbContext db) : IParticipationEvidence
{
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, bool>> FindAsync(IReadOnlyCollection<Guid> people, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        var recipients = await db.Set<Notification>().AsNoTracking()
            .Where(n => ids.Contains(n.UserId))
            .Select(static n => n.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return recipients.ToDictionary(static id => id, static _ => false);
    }
}
