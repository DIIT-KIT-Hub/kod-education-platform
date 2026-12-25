using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Reassignment.Services;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// Changes the documents one by one, each with its own audit entry and events in its own save: a document somebody acts on
/// at the same moment is left as it is, and a run that is cut off is simply repeated. The annexes of a document change with
/// it, or nothing does.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="routes">The routes the user may change.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="packages">Reads a document with its annexes and records the replacement on each.</param>
/// <param name="seals">Whether the new person keeps the seal a step asks for.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ReassignDocumentsHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    ManagedRoutes routes,
    IAuditLogger audit,
    DocumentPackages packages,
    SealKeepers seals,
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
        var waiting = await routes.GetDocumentsOfAsync(from, cancellationToken);
        var total = await waiting.CountAsync(cancellationToken);
        var documents = db.Documents;
        var possible = waiting
            .Where(m => documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id)
                && d.Signers.Any(s => s.UserId == from && s.Status == SignerStatus.Pending && allowed.Contains(s.Role))))
            .Where(m => !documents.Any(d => (d.Id == m.Id || d.PackageId == m.Id)
                && d.Signers.Any(s => s.UserId == to || (s.UserId == from && s.Status != SignerStatus.Pending && s.Status != SignerStatus.Superseded))));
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
    /// Replaces the person on one document and its annexes.
    /// </summary>
    /// <param name="documentId">The main document.</param>
    /// <param name="request">The two people.</param>
    /// <param name="userId">Who replaces them.</param>
    /// <param name="allowed">The roles the new person may take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was done.</returns>
    private async Task<bool> ReplaceAsync(Guid documentId, ReassignDocumentsCommand request, Guid userId, List<ParticipantRole> allowed, CancellationToken cancellationToken)
    {
        var package = await packages.LoadAsync(db.Documents.Include(static d => d.Signers), documentId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (package is null
            || !package.CanReassign(request.FromId, request.ToId, now)
            || !package.Documents.SelectMany(static d => d.Signers).Any(s => s.UserId == request.FromId && s.Status == SignerStatus.Pending && allowed.Contains(s.Role)))
        {
            return false;
        }

        // The seal of this very organization: whoever keeps that of another one could not put it.
        if (package.Documents.Any(d => d.Signers.Any(s => s.UserId == request.FromId && s is { Status: SignerStatus.Pending, Role: ParticipantRole.Seal }))
            && !(await seals.FindAsync([request.ToId], package.Main.OrganizationUnitId, cancellationToken)).Contains(request.ToId))
        {
            return false;
        }

        package.Reassign(request.FromId, request.ToId, userId, now);
        packages.Record(AuditActions.DocumentReassigned, package);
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
