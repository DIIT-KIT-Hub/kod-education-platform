using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;

namespace ODC.Modules.Notifications.Notifications.Services;

/// <summary>
/// Who may still be told about something of the organization (scoped): its members (people with a position there) and
/// the guests it admitted (a signer, a chat member of another organization: an admitted participation). A person who
/// left is neither (review R2-Q05): their documents stay in the organization and the other person of a one-to-one chat
/// keeps it as history, but they no longer read or hear of any of it — only of what a member admits them to again after
/// they left (a route, a chat), as a guest. A reply under the
/// news also reaches its visitors (any participation: a reader who commented on its news of the whole cabinet), and the
/// requests to the platform support are no organization's work: the organization only keeps the notification for a
/// person who works there (<see cref="INotifier.NotifyWhereTheyWorkAsync"/>).
/// </summary>
/// <param name="db">The organization's database (the positions).</param>
/// <param name="master">The master database (the participations).</param>
/// <param name="organization">The organization.</param>
internal sealed class NotificationRecipients(OrganizationDbContext db, MasterDbContext master, OrganizationContext organization)
{
    /// <summary>
    /// Whether a kind of notification is about the platform rather than the organization (a request to the support).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True for the requests to the support.</returns>
    public static bool IsAboutThePlatform(NotificationKind kind) => kind is NotificationKind.TicketCreated
        or NotificationKind.TicketReply or NotificationKind.TicketStatusChanged or NotificationKind.TicketAssigned;

    /// <summary>
    /// Whether a kind of notification also reaches the organization's visitors (not only its admitted guests).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True for the replies under news.</returns>
    public static bool ReachesVisitors(NotificationKind kind) => kind is NotificationKind.NewsReply;

    /// <summary>
    /// The people among some who may be told about a kind of thing here (two reads at most).
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="kind">The kind of notification.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Those who may.</returns>
    public async Task<List<Guid>> FindAmongAsync(IReadOnlyCollection<Guid> people, NotificationKind kind, CancellationToken cancellationToken)
    {
        var ids = people.ToList();
        if (ids.Count == 0 || IsAboutThePlatform(kind))
        {
            return ids;
        }

        var members = await db.StaffPositions.AsNoTracking().Where(p => ids.Contains(p.UserId)).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken);
        var others = ids.Except(members).ToList();
        if (others.Count == 0)
        {
            return members;
        }

        var here = organization.Require().Id;
        var visitors = ReachesVisitors(kind);
        var guests = await master.Participations.AsNoTracking()
            .Where(p => p.OrganizationId == here && others.Contains(p.UserId) && (visitors || p.Admitted))
            .Select(static p => p.UserId)
            .ToListAsync(cancellationToken);
        return [.. members, .. guests];
    }
}
