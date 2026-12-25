using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The one place that works out whether the disagreements on a contract are settled. Nothing of it is stored: it follows from
/// the linked protocols and their states at the moment it is asked, so no way a route ends can leave it behind.
/// <see cref="Of"/> and <see cref="In"/> say the same, one of the protocols read and one to the database. An annulled protocol,
/// and one archived before its parties completed it, counts for nothing. A completed protocol of settlement settles whatever
/// was linked before it took effect; disagreements linked later are new ones.
/// </summary>
public static class ContractDisagreements
{
    /// <summary>
    /// The state of the disagreements on one contract.
    /// </summary>
    /// <param name="protocols">Its protocols, those the user sees.</param>
    /// <returns>The state and since when it is so; no moment while there are none.</returns>
    public static (ContractDisagreementState State, DateTimeOffset? Since) Of(IReadOnlyCollection<ContractProtocol> protocols)
    {
        ArgumentNullException.ThrowIfNull(protocols);
        var settlements = protocols
            .Where(static p => p.Kind == DocumentLinkKind.SettlementTo && p.IsCompleted)
            .Select(static p => p.SettlesAt)
            .Order()
            .ToList();
        var disagreements = protocols.Where(static p => p.Kind == DocumentLinkKind.DisagreementsTo).ToList();
        var unsettled = disagreements.FindAll(p => p.IsOpen && !settlements.Exists(s => s >= p.LinkedAt));
        if (unsettled.Count > 0)
        {
            return (ContractDisagreementState.Raised, unsettled.Min(static p => p.LinkedAt));
        }

        // Each protocol was settled by its own completion or by the first settlement after it; the last of them ended it all.
        var settled = disagreements
            .Where(static p => p.IsCompleted || p.IsOpen)
            .Select(p => p.IsCompleted ? p.SettlesAt : settlements.Find(s => s >= p.LinkedAt))
            .ToList();
        if (settled.Count > 0)
        {
            return (ContractDisagreementState.Settled, settled.Max());
        }

        if (settlements.Count > 0)
        {
            return (ContractDisagreementState.Settled, settlements[0]);
        }

        return (ContractDisagreementState.None, null);
    }

    /// <summary>
    /// The contracts whose disagreements are in a state.
    /// </summary>
    /// <param name="contracts">The cards.</param>
    /// <param name="state">The state.</param>
    /// <param name="links">The links that count (those the user is told of).</param>
    /// <param name="documents">The documents that count (those the user sees).</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<ContractTerms> In(
        IQueryable<ContractTerms> contracts,
        ContractDisagreementState state,
        IQueryable<DocumentLink> links,
        IQueryable<Document> documents)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        var unsettled = Unsettled(links, documents);
        if (state == ContractDisagreementState.Raised)
        {
            return contracts.Where(t => unsettled.Any(l => l.ToId == t.DocumentId));
        }

        var completed = Completed(links, documents);
        var agreed = contracts.Where(t => !unsettled.Any(l => l.ToId == t.DocumentId));
        return state == ContractDisagreementState.Settled
            ? agreed.Where(t => completed.Any(l => l.ToId == t.DocumentId))
            : agreed.Where(t => !completed.Any(l => l.ToId == t.DocumentId));
    }

    /// <summary>
    /// The links of the protocols of disagreements nobody settled yet.
    /// </summary>
    /// <param name="links">The links that count.</param>
    /// <param name="documents">The documents that count.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<DocumentLink> Unsettled(IQueryable<DocumentLink> links, IQueryable<Document> documents)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(documents);
        var settlements = Completed(links, documents).Where(static l => l.Kind == DocumentLinkKind.SettlementTo);
        return links.Where(l => l.Kind == DocumentLinkKind.DisagreementsTo
            && documents.Any(d => d.Id == l.FromId
                && (d.Status == DocumentStatus.Draft || d.Status == DocumentStatus.InSigning || d.Status == DocumentStatus.Rejected))
            && !settlements.Any(s => s.ToId == l.ToId
                && (s.CreatedAt >= l.CreatedAt || documents.Any(d => d.Id == s.FromId && d.CompletedAt >= l.CreatedAt))));
    }

    /// <summary>
    /// The links of the completed protocols of both kinds.
    /// </summary>
    /// <param name="links">The links that count.</param>
    /// <param name="documents">The documents that count.</param>
    /// <returns>The restricted query.</returns>
    private static IQueryable<DocumentLink> Completed(IQueryable<DocumentLink> links, IQueryable<Document> documents)
        => links.Where(l => (l.Kind == DocumentLinkKind.DisagreementsTo || l.Kind == DocumentLinkKind.SettlementTo)
            && documents.Any(d => d.Id == l.FromId
                && (d.Status == DocumentStatus.Signed
                    || d.Status == DocumentStatus.Approved
                    || d.ArchivedFrom == DocumentStatus.Signed
                    || d.ArchivedFrom == DocumentStatus.Approved)));
}
