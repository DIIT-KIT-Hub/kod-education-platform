using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// The protocols of disagreements of the contracts as the current user sees them (scoped). A protocol they do not see, or a link
/// they are not told of yet, is neither listed nor counted, so the state may differ between two people: it never tells of a
/// document that is hidden from the reader.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Which documents the user sees and how.</param>
/// <param name="links">The links the user is told of.</param>
internal sealed class ContractProtocols(OrganizationDbContext db, DocumentVisibility visibility, DocumentLinkDesk links)
{
    /// <summary>
    /// Reads the protocols of contracts.
    /// </summary>
    /// <param name="contractIds">The documents of the contracts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The protocols by their contract, the newest link first.</returns>
    public async Task<ILookup<Guid, ContractProtocol>> ReadAsync(List<Guid> contractIds, CancellationToken cancellationToken)
    {
        var shown = await links.GetShownAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        var withheld = await visibility.GetWithheldAsync(cancellationToken);
        var protocols = await shown
            .Where(l => contractIds.Contains(l.ToId) && (l.Kind == DocumentLinkKind.DisagreementsTo || l.Kind == DocumentLinkKind.SettlementTo))
            .Join(visible, static l => l.FromId, static d => d.Id, static (l, d) => new { Link = l, Document = d })
            .OrderByDescending(static p => p.Link.CreatedAt)
            .ThenBy(static p => p.Link.Id)
            .Select(p => new ContractProtocol(
                p.Link.ToId,
                p.Document.Id,
                p.Document.RegistrationNumber,
                withheld.Contains(p.Document.Id) ? p.Document.SentVersion!.Title : p.Document.Title,
                p.Link.Kind,
                p.Link.CreatedAt,
                p.Document.Status,
                p.Document.ArchivedFrom,
                p.Document.CompletedAt))
            .ToListAsync(cancellationToken);
        return protocols.ToLookup(static p => p.ContractId);
    }

    /// <summary>
    /// The contracts whose disagreements are in a state, as the user sees them.
    /// </summary>
    /// <param name="cards">The cards.</param>
    /// <param name="state">The state.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The restricted query.</returns>
    public async Task<IQueryable<ContractTerms>> FilterAsync(IQueryable<ContractTerms> cards, ContractDisagreementState state, CancellationToken cancellationToken)
    {
        var shown = await links.GetShownAsync(cancellationToken);
        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking(), cancellationToken);
        return ContractDisagreements.In(cards, state, shown, visible);
    }
}
