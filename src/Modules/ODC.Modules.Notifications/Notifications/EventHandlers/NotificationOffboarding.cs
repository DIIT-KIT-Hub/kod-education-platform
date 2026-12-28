using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Deletes what a person who left the organization was told there as a member, read ones too: the titles of documents and the
/// quotations of messages would otherwise wait for them, and open to them again as a guest let in later, who sees neither the
/// documents nor the chats of that time. The rules of a late delivery are those of the chats (review R2-Q04): a person who
/// holds a position here again by then has come back and loses nothing, and otherwise only what came up to the departure
/// (<see cref="Member.LeftAt"/>) goes, so what a guest let in since was told stays. What is about the platform, not the
/// organization (their requests to the support, replies under the news), stays too. A second delivery finds nothing left.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="notifier">Deletes the notifications.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class NotificationOffboarding(OrganizationDbContext db, INotifier notifier, TimeProvider timeProvider) : IDomainEventHandler<LeftOrganization>
{
    /// <inheritdoc />
    public async Task HandleAsync(LeftOrganization domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var person = domainEvent.UserId;
        if (await db.StaffPositions.AsNoTracking().AnyAsync(p => p.UserId == person, cancellationToken))
        {
            return;
        }

        // The moment of the departure; one announced before the moment was recorded (an earlier version) counts as now.
        var departure = await db.Members.AsNoTracking().Where(m => m.Id == person).Select(static m => m.LeftAt).FirstOrDefaultAsync(cancellationToken)
            ?? timeProvider.GetUtcNow();
        await notifier.ForgetForAsync(person, departure, cancellationToken);
    }
}
