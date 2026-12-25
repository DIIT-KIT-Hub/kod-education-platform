using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CancelDestructionAct;

/// <summary>
/// Cancels the act and frees its cases. Whoever works with the act may: stopping a destruction needs no second person.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="acts">The shared rules of the acts.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class CancelDestructionActHandler(OrganizationDbContext db, DestructionActDesk acts, ICurrentUser currentUser, TimeProvider time)
    : IRequestHandler<CancelDestructionActCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CancelDestructionActCommand request, CancellationToken cancellationToken)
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

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            found.Value.Cancel(me, time.GetUtcNow());
            await acts.FreeCasesAsync(found.Value, cancellationToken);
            acts.Record(AuditActions.DestructionActCancelled, found.Value);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
