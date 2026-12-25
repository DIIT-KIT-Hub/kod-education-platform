using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;

/// <summary>
/// Refuses the act in the name of whoever could still approve it, and frees its cases.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class RefuseDestructionActHandler(OrganizationDbContext db, DestructionActDesk acts, ICurrentUser currentUser, TimeProvider time)
    : IRequestHandler<RefuseDestructionActCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RefuseDestructionActCommand request, CancellationToken cancellationToken)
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

        var act = found.Value;
        var mayRefuse = (act.Awaits(DestructionApprover.Expert) && await acts.MayActAsync(act, DestructionApprover.Expert, cancellationToken))
            || (act.Awaits(DestructionApprover.Head) && await acts.MayActAsync(act, DestructionApprover.Head, cancellationToken));
        if (act.State == DestructionActState.Pending && !mayRefuse)
        {
            return Error.Forbidden();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            act.Refuse(me, request.Reason, time.GetUtcNow());
            await acts.FreeCasesAsync(act, cancellationToken);
            acts.Record(AuditActions.DestructionActRefused, act);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
