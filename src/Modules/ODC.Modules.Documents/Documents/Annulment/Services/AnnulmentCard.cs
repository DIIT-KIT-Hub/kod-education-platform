using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Annulment.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// What the cards of a document and of the act that annuls it tell of each other (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who sees a document.</param>
internal sealed class AnnulmentCard(OrganizationDbContext db, DocumentService desk)
{
    /// <summary>
    /// Names everybody an annulment of a completed document would be sent to (<see cref="Document.FindParties"/>).
    /// </summary>
    /// <param name="document">The document with its route and its people.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <returns>The parties in the order of the route; none when nobody signed or approved it.</returns>
    public static IReadOnlyList<AnnulmentPartyDto> DescribeParties(Document document, IReadOnlyDictionary<Guid, string> positions)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(positions);
        return [.. document.FindParties().Select(party => Describe(document, party, positions))];
    }

    /// <summary>
    /// Describes the annulment of a document; an annex tells that of its main document.
    /// </summary>
    /// <param name="document">A document the user sees.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The annulment, or <see langword="null"/> when none is under way and the document is in force.</returns>
    public async Task<DocumentAnnulmentDto?> DescribeAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var annulledAt = document.AnnulledAt;
        var actId = document.AnnulmentActId;
        if (document.PackageId is { } mainId)
        {
            actId = await db.Documents.AsNoTracking().Where(d => d.Id == mainId).Select(static d => d.AnnulmentActId).FirstOrDefaultAsync(cancellationToken);
        }

        if (actId is not { } id)
        {
            return annulledAt is null ? null : new DocumentAnnulmentDto(annulledAt, null, null, null, null, 0, 0);
        }

        var act = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(static d => new
            {
                d.RegistrationNumber,
                d.AnnulmentGrounds,
                d.SubmittedAt,
                Parties = d.Signers.Count(static s => s.Status != SignerStatus.Superseded) + d.InvitedSigners.Count,
                Agreed = d.Signers.Count(static s => s.Status == SignerStatus.Signed || s.Status == SignerStatus.Approved)
                    + d.InvitedSigners.Count(static i => i.Status == SignerStatus.Signed),
            })
            .FirstAsync(cancellationToken);
        return new DocumentAnnulmentDto(
            annulledAt,
            await desk.IsVisibleAsync(id, cancellationToken) ? id : null,
            act.RegistrationNumber,
            act.AnnulmentGrounds,
            act.SubmittedAt,
            act.Agreed,
            act.Parties);
    }

    /// <summary>
    /// Names the document an act is about.
    /// </summary>
    /// <param name="document">A document the user sees.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or <see langword="null"/> when the given one is no act.</returns>
    public async Task<AnnulledByActDto?> FindOriginalAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.IsAnnulmentAct)
        {
            return null;
        }

        if (document.AnnulsDocumentId is not { } originalId)
        {
            // The document was destroyed with its case; the act itself tells whether its parties agreed.
            return new AnnulledByActDto(null, null, (document.ArchivedFrom ?? document.Status) is DocumentStatus.Signed or DocumentStatus.Approved);
        }

        var original = await db.Documents.AsNoTracking()
            .Where(d => d.Id == originalId)
            .Select(static d => new { d.RegistrationNumber, d.AnnulmentActId, d.AnnulledAt })
            .FirstAsync(cancellationToken);
        return new AnnulledByActDto(
            await desk.IsVisibleAsync(originalId, cancellationToken) ? originalId : null,
            original.RegistrationNumber,
            original.AnnulledAt is not null && original.AnnulmentActId == document.Id);
    }

    /// <summary>
    /// Names one party.
    /// </summary>
    /// <param name="document">The document with its route and its people.</param>
    /// <param name="party">The party.</param>
    /// <param name="positions">The positions of the participants.</param>
    /// <returns>What the card tells of it.</returns>
    private static AnnulmentPartyDto Describe(Document document, RouteParticipant party, IReadOnlyDictionary<Guid, string> positions)
    {
        if (party.Invitee is { } invitee)
        {
            var invited = document.InvitedSigners.First(i => i.Invitee == invitee);
            return new AnnulmentPartyDto(invited.Id, invited.Name, null, party.Role, null);
        }

        var person = document.Signers.First(s => s.UserId == party.UserId).User!;
        return new AnnulmentPartyDto(person.Id, person.FullName, positions.GetValueOrDefault(person.Id), party.Role, person.PhotoId);
    }
}
