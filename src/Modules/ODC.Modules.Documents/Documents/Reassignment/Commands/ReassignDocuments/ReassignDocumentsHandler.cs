using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// Changes the documents one by one, each with its own audit entry and events in its own save: a document somebody acts on
/// at the same moment is left as it is, and a run that is cut off is simply repeated.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The routes the user may change.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ReassignDocumentsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    ManagedRoutes routes,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<ReassignDocumentsCommand, Result<ReassignmentResultDto>>
{
    /// <summary>
    /// The most documents one run changes.
    /// </summary>
    public const int MaxDocuments = 500;

    /// <inheritdoc />
    public async Task<Result<ReassignmentResultDto>> HandleAsync(ReassignDocumentsCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var (from, to) = (request.FromId, request.ToId);
        if (await routes.CheckPeopleAsync(from, to, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var allowed = await routes.GetRolesOfAsync(to, cancellationToken);
        var steps = await routes.GetStepsAsync(from, cancellationToken);
        var total = await steps.CountAsync(cancellationToken);
        var documents = db.Documents;
        var possible = steps
            .Where(s => allowed.Contains(s.Role))
            .Join(documents, static s => s.DocumentId, static d => d.Id, static (_, d) => d)
            .Where(d => !d.Signers.Any(o => o.UserId == to));
        var count = await possible.CountAsync(cancellationToken);
        var chosen = await possible
            .OrderBy(static d => d.SubmittedAt)
            .ThenBy(static d => d.Id)
            .Select(static d => d.Id)
            .Take(MaxDocuments)
            .ToListAsync(cancellationToken);

        var replaced = 0;
        foreach (var id in chosen)
        {
            if (await ReplaceAsync(id, request, me, allowed, cancellationToken))
            {
                replaced++;
            }
        }

        var remaining = Math.Max(0, count - chosen.Count);
        return new ReassignmentResultDto(replaced, Math.Max(0, total - replaced - remaining), remaining);
    }

    /// <summary>
    /// Replaces the person on one document.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="request">The two people.</param>
    /// <param name="userId">Who replaces them.</param>
    /// <param name="allowed">The roles the new person may take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was done.</returns>
    private async Task<bool> ReplaceAsync(Guid documentId, ReassignDocumentsCommand request, Guid userId, List<ParticipantRole> allowed, CancellationToken cancellationToken)
    {
        // Every document stands alone: what the one before left in the unit of work is saved already.
        db.DiscardChanges();
        var document = await db.Documents.Include(static d => d.Signers).FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (document is null
            || !document.CanReassign(request.FromId, request.ToId, now)
            || !document.Signers.Any(s => s.UserId == request.FromId && s.Status == SignerStatus.Pending && allowed.Contains(s.Role)))
        {
            return false;
        }

        document.Reassign(request.FromId, request.ToId, userId, now);
        audit.Add(AuditActions.DocumentReassigned, nameof(Document), document.Id.ToString(), document.RegistrationNumber);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // A participant decided at the same moment: their decision stands, and the person may choose to run it again.
            audit.Discard();
            db.DiscardChanges();
            return false;
        }
    }
}
