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
    /// entry of the platform's audit trail, in one transaction (review R5-V08). Every approval is inserted on its own with
    /// <c>ON CONFLICT (kind, value) DO NOTHING</c>: one another operator approved at the same moment (two lists that
    /// bring the same new certificate) stands, and every other approval of this list is still written — a unique
    /// violation of one row no longer rolls back the rest while the audit says they were approved. The transaction then
    /// reads them back and fails unless every approval the list needs is there.
    /// </summary>
    /// <param name="list">The approved list.</param>
    /// <param name="novelty">What it brings that nobody trusted before.</param>
    /// <param name="details">The details of the audit entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the approval is saved.</returns>
    /// <exception cref="InvalidOperationException">When the master database does not hold every approval afterwards.</exception>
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
        await ModelRules.InTransactionAsync(
            master,
            async token =>
            {
                // A retry of the execution strategy starts again from nothing.
                master.ChangeTracker.Clear();
                foreach (var approval in approvals)
                {
                    await master.Database.ExecuteSqlAsync(
                        $"INSERT INTO trust_list_approvals (id, kind, value, description, list_tag, approved_at) VALUES ({approval.Id}, {approval.Kind.ToString()}, {approval.Value}, {approval.Description}, {approval.ListTag}, {approval.ApprovedAt}) ON CONFLICT (kind, value) DO NOTHING",
                        token);
                }

                if (await MissingAsync(master, approvals, token) is { Count: > 0 } missing)
                {
                    throw new InvalidOperationException($"The master database does not hold the approvals {string.Join(", ", missing)}: the trust list is not approved.");
                }

                // The audit writer saves the master's unit of work: inside this transaction, so the entry and the approvals
                // are written together.
                await audit.WriteAsync(AuditActions.TrustListApproved, null, Operator, details, token);
                return true;
            },
            cancellationToken);
    }

    /// <summary>
    /// The approvals of a list the master database does not hold.
    /// </summary>
    /// <param name="master">The master database.</param>
    /// <param name="approvals">The approvals the list needs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The missing ones (kind and value), empty when every one is there.</returns>
    private static async Task<List<string>> MissingAsync(MasterDbContext master, List<TrustApproval> approvals, CancellationToken cancellationToken)
    {
        var values = approvals.Select(static a => a.Value).ToList();
        var stored = await master.Set<TrustApproval>()
            .AsNoTracking()
            .Where(a => values.Contains(a.Value))
            .Select(static a => new { a.Kind, a.Value })
            .ToListAsync(cancellationToken);
        return [.. approvals.Where(a => !stored.Any(s => s.Kind == a.Kind && s.Value == a.Value)).Select(static a => $"{a.Kind} {a.Value}")];
    }
}
