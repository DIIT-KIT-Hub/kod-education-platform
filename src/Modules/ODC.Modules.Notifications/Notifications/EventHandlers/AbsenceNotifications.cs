using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells a person that somebody else recorded their absence, and a substitute that they were named: a substitute sees and
/// decides what waits for the absent person, so neither may learn of it by chance (review R2-E02). The page of one's own
/// profile shows the absences.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class AbsenceNotifications(OrganizationDbContext db, INotifier notifier) : IDomainEventHandler<AbsenceRecorded>
{
    /// <summary>
    /// The page with the person's own absences.
    /// </summary>
    private const string Page = "/profile";

    /// <inheritdoc />
    public async Task HandleAsync(AbsenceRecorded domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var (member, substitute) = (domainEvent.MemberId, domainEvent.SubstituteId);
        var people = await db.Members.AsNoTracking().Where(m => m.Id == member || m.Id == substitute).ToDictionaryAsync(static m => m.Id, cancellationToken);
        if (!people.TryGetValue(member, out var absent) || !people.TryGetValue(substitute, out var acting))
        {
            return;
        }

        var days = string.Create(CultureInfo.InvariantCulture, $"{domainEvent.StartsOn:dd.MM.yyyy} – {domainEvent.EndsOn:dd.MM.yyyy}");
        await notifier.NotifyAsync(new NotificationDraft(NotificationKind.AbsenceRecorded, domainEvent.ActorId, domainEvent.AbsenceId, acting.FullName, days, Page), [member], cancellationToken);
        await notifier.NotifyAsync(new NotificationDraft(NotificationKind.SubstituteAppointed, domainEvent.ActorId, domainEvent.AbsenceId, absent.FullName, days, Page), [substitute], cancellationToken);
    }
}
