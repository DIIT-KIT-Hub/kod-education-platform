using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;

/// <summary>
/// Records the approval. Two approvals at once race for the act, so one person never gives both.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class ApproveDestructionActHandler(OrganizationDbContext db, DestructionActDesk acts, ICurrentUser currentUser, TimeProvider time)
    : IRequestHandler<ApproveDestructionActCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ApproveDestructionActCommand request, CancellationToken cancellationToken)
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
        if (!await acts.MayActAsync(act, request.As, cancellationToken))
        {
            return Error.Forbidden();
        }

        if (await acts.CheckCasesAsync([.. act.Cases.Select(static c => c.CaseFileId)], cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            act.Approve(request.As, me, time.GetUtcNow());
            acts.Record(AuditActions.DestructionActApproved, act, request.As == DestructionApprover.Expert ? "експертна комісія" : "керівник");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
