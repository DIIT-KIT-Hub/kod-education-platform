using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// What the server does by itself with the invitations of an organization: ends those that ran out of time or whose document
/// moved on, and sends the letters a request that died in between left behind.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="invitations">The invitations.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExternalUpkeep(OrganizationDbContext db, ExternalInvitations invitations, IAuditLogger audit, TimeProvider timeProvider)
{
    /// <summary>
    /// How many invitations one round takes.
    /// </summary>
    private const int BatchSize = 200;

    /// <summary>
    /// How long a letter may wait for the request that writes it.
    /// </summary>
    private static readonly TimeSpan LetterDelay = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Does one round.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many invitations ran out of time.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var expired = await ExpireAsync(cancellationToken);
        db.DiscardChanges();
        var before = timeProvider.GetUtcNow() - LetterDelay;
        var documents = db.Documents;
        var behind = await db.Set<ExternalInvitation>().AsNoTracking()
            .Where(static i => i.State == ExternalInvitationState.Pending || i.State == ExternalInvitationState.Identified)
            .Where(i => i.CreatedAt < before
                && (i.PendingCode != null || !documents.Any(d => d.Id == i.DocumentId && d.Status == DocumentStatus.InSigning && d.SubmittedAt == i.SentAt)))
            .Select(static i => i.DocumentId)
            .Distinct()
            .OrderBy(static id => id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        foreach (var id in behind)
        {
            try
            {
                await invitations.SettleAsync(id, cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Somebody acts on it at this moment: the next round looks again.
                audit.Discard();
            }

            db.DiscardChanges();
        }

        return expired;
    }

    /// <summary>
    /// Ends the invitations that ran out of time.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their number.</returns>
    private async Task<int> ExpireAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var due = await db.Set<ExternalInvitation>()
            .Where(i => (i.State == ExternalInvitationState.Pending || i.State == ExternalInvitationState.Identified) && i.ExpiresAt <= now)
            .OrderBy(static i => i.ExpiresAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        var count = 0;
        foreach (var invitation in due)
        {
            var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Include(static d => d.InvitedSigners).FirstAsync(d => d.Id == invitation.DocumentId, cancellationToken);
            invitation.End(ExternalInvitationState.Expired, now);
            invitations.Record(AuditActions.ExternalInvitationExpired, document, invitation.InvitedSignerId);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                count++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Signed, refused or sent again at this very moment.
                audit.Discard();
                db.Entry(invitation).State = EntityState.Detached;
            }
        }

        return count;
    }
}
