using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;

/// <summary>
/// Begins the execution: the act and its cases are marked in one save with the audit entry, and only then does the
/// background service destroy anything. A legal hold placed at the same moment changes a case too, so one of the two loses.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="signal">Wakes the background service.</param>
/// <param name="organization">The organization.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class ExecuteDestructionActHandler(
    OrganizationDbContext db,
    CaseFileDesk desk,
    DestructionActDesk acts,
    DestructionSignal signal,
    OrganizationContext organization,
    ICurrentUser currentUser,
    TimeProvider time) : IRequestHandler<ExecuteDestructionActCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ExecuteDestructionActCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await acts.FindAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        // Whoever prepared the act keeps its cases still, and whoever approved it as the head decides on them still.
        var act = found.Value;
        var mayExecute = (act.PreparedById == me && await acts.MayActAsync(act, DestructionApprover.Expert, cancellationToken))
            || (act.HeadId == me && await acts.MayActAsync(act, DestructionApprover.Head, cancellationToken));
        if (!mayExecute)
        {
            return Error.Forbidden();
        }

        var result = await DomainErrors.RunGuardedAsync(async () =>
        {
            act.BeginExecution(me, request.Number, time.GetUtcNow());

            // Read before the checks, so whatever changes a case after them fails this save.
            var ids = act.Cases.Select(static c => c.CaseFileId).ToList();
            var cases = await db.CaseFiles.Where(c => ids.Contains(c.Id)).ToListAsync(cancellationToken);
            if (cases.Count != ids.Count || !act.Cases.All(listed => cases.Exists(c => c.Id == listed.CaseFileId && c.DocumentCount == listed.DocumentCount)))
            {
                return DestructionActDesk.Changed();
            }

            if (await acts.CheckCasesAsync(ids, cancellationToken) is { } refusal)
            {
                return refusal;
            }

            var today = desk.Today;
            cases.ForEach(c => c.BeginDestruction(act.Id, today));
            acts.Record(AuditActions.DestructionStarted, act);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
        if (result.IsSuccess)
        {
            signal.Request(organization.Require().Id);
        }

        return result;
    }
}
