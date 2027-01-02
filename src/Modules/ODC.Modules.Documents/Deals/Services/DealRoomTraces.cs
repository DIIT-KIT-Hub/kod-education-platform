using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Deals.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;

namespace ODC.Modules.Documents.Deals.Services;

/// <summary>
/// What goes with an erased person: the names of the files they offered in deal rooms, which may hold theirs, and the reasons
/// they gave or were given. That a file was offered, by whom and what was decided stays: it is the history of the deal.
/// </summary>
internal sealed class DealRoomTraces : IMemberTraces
{
    /// <inheritdoc />
    public async Task ForgetAsync(OrganizationDbContext organization, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(members);
        var offers = await organization.DealRoomOffers
            .Where(o => members.Contains(o.SubmittedById) || (o.Reason != null && o.DecidedById != null && members.Contains(o.DecidedById.Value)))
            .ToListAsync(cancellationToken);
        foreach (var offer in offers)
        {
            // The type of a file is read from the end of its name when the offer is accepted, so that stays.
            offer.Erase(members.Contains(offer.SubmittedById) ? "file" + Path.GetExtension(offer.FileName) : offer.FileName);
        }

        var events = await organization.DealRoomEvents
            .Where(e => e.Subject != null && e.PersonId != null && members.Contains(e.PersonId.Value))
            .ToListAsync(cancellationToken);
        foreach (var told in events)
        {
            told.Erase();
        }
    }
}
