using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// The operator's decisions about downloaded trust lists (review R3-T06), kept in the master database
/// (<see cref="TrustApproval"/>, table <c>trust_list_approvals</c>) so one decision holds for every server: what a list
/// brings that nobody trusted before — a CA certificate (an anchor of the signers' chains) or a provider's server (an
/// address the relay and the IIT library contact) neither shipped with the application, nor in the current list, nor
/// approved — and the approval of a list that brings some. A provider list the operator approved as a whole counts as
/// known; removals and changes that bring no new certificate or server need no approval.
/// </summary>
/// <param name="store">The trust list store (the current and the shipped list).</param>
/// <param name="scopes">Creates the scopes of the database work (this service is a singleton).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class TrustDecisions(TrustListStore store, IServiceScopeFactory scopes, TimeProvider timeProvider)
{
    /// <summary>
    /// Who approves: the operator at the server's console.
    /// </summary>
    private const string Operator = "operator";

    /// <summary>
    /// What a downloaded list brings that nobody trusted before.
    /// </summary>
    /// <param name="list">The downloaded list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The new certificates and servers (empty: the list may become current).</returns>
    public async Task<TrustNovelty> NoveltyAsync(TrustList list, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        var current = store.Current;
        var bundled = store.Bundled;
        var certificates = list.Fingerprints.Where(f => !current.Fingerprints.Contains(f) && bundled?.Fingerprints.Contains(f) != true).ToHashSet(StringComparer.Ordinal);
        var hosts = list.Hosts.Where(h => !current.Hosts.Contains(h) && bundled?.Hosts.Contains(h) != true).ToHashSet(StringComparer.Ordinal);
        if (certificates.Count == 0 && hosts.Count == 0)
        {
            return new TrustNovelty(certificates, hosts);
        }

        var digest = TrustListStore.ProvidersDigestOf(list);
        List<string> candidates = [.. certificates, .. hosts, digest];
        await using var scope = scopes.CreateAsyncScope();
        var approved = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<TrustApproval>()
            .AsNoTracking()
            .Where(a => candidates.Contains(a.Value))
            .Select(static a => new { a.Kind, a.Value })
            .ToListAsync(cancellationToken);

        certificates.ExceptWith(approved.Where(static a => a.Kind == TrustApprovalKind.Certificate).Select(static a => a.Value));
        if (approved.Any(a => a.Kind == TrustApprovalKind.Providers && a.Value == digest))
        {
            hosts.Clear();
        }
        else
        {
            hosts.ExceptWith(approved.Where(static a => a.Kind == TrustApprovalKind.Host).Select(static a => a.Value));
        }

        return new TrustNovelty(certificates, hosts);
    }

    /// <summary>
    /// Records the operator's approval of a list: its new certificates, its new servers and its provider list, with the
    /// entry of the platform's audit trail in the same save.
    /// </summary>
    /// <param name="list">The approved list.</param>
    /// <param name="novelty">What it brings that nobody trusted before.</param>
    /// <param name="details">The details of the audit entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the approval is saved.</returns>
    public async Task RecordAsync(TrustList list, TrustNovelty novelty, string details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(novelty);
        var tag = TrustListStore.TagOf(list);
        var now = timeProvider.GetUtcNow();
        List<TrustApproval> approvals =
        [
            .. list.CertificatesWith(novelty.Certificates).Select(c => new TrustApproval(TrustApprovalKind.Certificate, TrustList.Fingerprint(c), c.Subject, tag, now)),
            .. novelty.Hosts.Order(StringComparer.Ordinal).Select(h => new TrustApproval(TrustApprovalKind.Host, h, null, tag, now)),
            new TrustApproval(TrustApprovalKind.Providers, TrustListStore.ProvidersDigestOf(list), null, tag, now),
        ];

        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLogger>();
        var values = approvals.Select(static a => a.Value).ToList();
        var existing = await master.Set<TrustApproval>()
            .AsNoTracking()
            .Where(a => values.Contains(a.Value))
            .Select(static a => new { a.Kind, a.Value })
            .ToListAsync(cancellationToken);
        master.Set<TrustApproval>().AddRange(approvals.Where(a => !existing.Any(e => e.Kind == a.Kind && e.Value == a.Value)));

        try
        {
            // The audit writer saves the master's unit of work: the approvals and the entry go in one save.
            await audit.WriteAsync(AuditActions.TrustListApproved, null, Operator, details, cancellationToken);
            await master.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception))
        {
            // Another operator approved the same at the same moment: the decision stands, the entry is written alone.
            master.ChangeTracker.Clear();
            await audit.WriteAsync(AuditActions.TrustListApproved, null, Operator, details, cancellationToken);
        }
    }
}
