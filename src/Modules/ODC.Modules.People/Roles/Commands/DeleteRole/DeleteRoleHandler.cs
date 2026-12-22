using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Roles.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Commands.DeleteRole;

/// <summary>
/// Deletes the role when allowed.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (positions with the role).</param>
/// <param name="audit">The audit logger.</param>
/// <param name="cache">The cache of permissions per organization.</param>
internal sealed class DeleteRoleHandler(MasterDbContext db, IAcrossOrganizations across, IAuditLogger audit, AccessCache cache) : IRequestHandler<DeleteRoleCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteRoleCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var role = await db.Roles.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
        if (role is null)
        {
            return RoleRules.NotFound();
        }

        if (role.IsSystem)
        {
            return Error.Validation(Texts.T("Системну роль не можна видалити."));
        }

        // A suspended organization comes back with its positions, so it counts too (audit finding TEN-06). Nobody holds a role
        // that is deleted, so the platform loses no administrator with it.
        if ((await across.ReadEveryEvenSuspendedAsync(organization => organization.StaffPositions.AnyAsync(p => p.RoleId == request.Id, cancellationToken), cancellationToken)).Exists(static p => p.Value))
        {
            return Error.Conflict(Texts.T("Роль призначено користувачам — спершу змініть їхні посади."));
        }

        db.Roles.Remove(role);
        audit.Add(AuditActions.RoleDeleted, nameof(Role), role.Id.ToString(), $"Видалено роль «{role.Name}»");
        await db.SaveChangesAsync(cancellationToken);
        cache.Changed();
        return Result.Success();
    }
}
