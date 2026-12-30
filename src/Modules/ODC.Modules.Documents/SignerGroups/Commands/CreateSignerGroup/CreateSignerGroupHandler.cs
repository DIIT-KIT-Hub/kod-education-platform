using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SignerGroups.Domain;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Modules.Documents.SignerGroups.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;

/// <summary>
/// Adds the group.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="groups">The shared rules of the groups.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class CreateSignerGroupHandler(OrganizationDbContext db, SignerGroupService groups, IAuditLogger audit) : IRequestHandler<CreateSignerGroupCommand, Result<Guid>>
{
    /// <summary>
    /// The error code of a group beyond the limit.
    /// </summary>
    public const string LimitCode = "signer_group_limit";

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateSignerGroupCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await DomainErrors.RunGuardedAsync<Guid>(() => ModelRules.InTransactionAsync<Result<Guid>>(
            db,
            async ct =>
            {
                // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
                db.DiscardChanges();
                audit.Discard();
                await CountLimits.LockAsync(db, "signer-groups", null, ct);
                if (await db.SignerGroups.CountAsync(ct) >= SignerGroup.MaxGroups)
                {
                    return Error.Validation(Texts.T("В організації вже {0} груп. Видаліть непотрібні, щоб додати нову.", SignerGroup.MaxGroups), LimitCode);
                }

                if (await groups.CheckPeopleAsync(request.MemberIds, [], ct) is { } refusal)
                {
                    return refusal;
                }

                var group = new SignerGroup(request.Name);
                group.SetMembers(request.MemberIds);
                db.SignerGroups.Add(group);
                var saved = await groups.SaveAsync(group, AuditActions.SignerGroupCreated, ct);
                return saved.IsSuccess ? group.Id : saved.Error;
            },
            async (created, ct) => created.IsSuccess && await db.SignerGroups.AnyAsync(g => g.Id == created.Value, ct),
            cancellationToken));
    }
}
