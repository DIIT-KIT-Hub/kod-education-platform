using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;

/// <summary>
/// Reads the act.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="holds">The legal holds.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class GetDestructionActHandler(OrganizationDbContext db, DestructionActDesk acts, LegalHolds holds, ICurrentUser currentUser, TimeProvider time)
    : IRequestHandler<GetDestructionActQuery, Result<DestructionActDto>>
{
    /// <inheritdoc />
    public async Task<Result<DestructionActDto>> HandleAsync(GetDestructionActQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var act = await (await acts.GetVisibleAsync(cancellationToken)).AsNoTracking()
            .Include(static a => a.Cases)
            .Include(static a => a.PreparedBy)
            .Include(static a => a.Expert)
            .Include(static a => a.Head)
            .Include(static a => a.EndedBy)
            .Include(static a => a.ExecutedBy)
            .FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken);
        if (act is null)
        {
            return DestructionActDesk.NotFound();
        }

        var ids = act.Cases.Select(static c => c.CaseFileId).ToList();
        var held = (await holds.HeldCases().Where(id => ids.Contains(id)).ToListAsync(cancellationToken)).ToHashSet();
        var left = await db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId != null && ids.Contains(d.CaseFileId.Value))
            .GroupBy(static d => d.CaseFileId!.Value)
            .Select(static g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(static g => g.Key, static g => g.Count, cancellationToken);
        var asExpert = await acts.MayActAsync(act, DestructionApprover.Expert, cancellationToken);
        var asHead = await acts.MayActAsync(act, DestructionApprover.Head, cancellationToken);
        var isNew = !act.Involves(me);
        var mayExecute = (act.PreparedById == me && asExpert) || (act.HeadId == me && asHead);
        return new DestructionActDto(
            act.Id,
            act.Name,
            act.State,
            act.Note,
            act.PreparedBy!.FullName,
            act.PreparedAt,
            act.Expert?.FullName,
            act.ExpertApprovedAt,
            act.Head?.FullName,
            act.HeadApprovedAt,
            act.ExpiresAt,
            act.EndedBy?.FullName,
            act.EndedAt,
            act.RefusalReason,
            act.ExecutedBy?.FullName,
            act.ExecutionStartedAt,
            act.ExecutedAt,
            [
                .. act.Cases.OrderBy(static c => c.Year).ThenBy(static c => c.Index, StringComparer.CurrentCultureIgnoreCase).Select(c => new DestructionActCaseDto(
                    c.CaseFileId,
                    c.Year,
                    c.Index,
                    c.Title,
                    c.RetentionKind,
                    c.RetentionYears,
                    c.ScheduleReference,
                    c.RetainUntil,
                    c.DocumentCount,
                    left.GetValueOrDefault(c.CaseFileId),
                    held.Contains(c.CaseFileId),
                    c.DestroyedAt)),
            ],
            isNew && asExpert && act.Awaits(DestructionApprover.Expert),
            isNew && asHead && act.Awaits(DestructionApprover.Head),
            act.State is DestructionActState.Pending or DestructionActState.Approved,
            mayExecute && act.CanExecute(me, time.GetUtcNow()));
    }
}
