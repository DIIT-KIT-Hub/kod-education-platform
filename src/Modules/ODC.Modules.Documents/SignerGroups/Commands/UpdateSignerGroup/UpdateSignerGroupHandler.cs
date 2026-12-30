using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;

/// <summary>
/// Changes the group.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="groups">The shared rules of the groups.</param>
internal sealed class UpdateSignerGroupHandler(OrganizationDbContext db, SignerGroupService groups) : IRequestHandler<UpdateSignerGroupCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateSignerGroupCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var group = await db.SignerGroups.Include(static g => g.Members).FirstOrDefaultAsync(g => g.Id == request.Id, cancellationToken);
        if (group is null)
        {
            return SignerGroupService.NotFound();
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, group)))
        {
            return Error.Concurrency();
        }

        if (await groups.CheckPeopleAsync(request.MemberIds, [.. group.Members.Select(static m => m.UserId)], cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            group.Rename(request.Name);
            group.SetMembers(request.MemberIds);
            return await groups.SaveAsync(group, AuditActions.SignerGroupUpdated, cancellationToken);
        });
    }
}
