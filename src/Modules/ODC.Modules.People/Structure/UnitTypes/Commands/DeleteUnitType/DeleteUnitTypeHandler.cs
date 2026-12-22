using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.DeleteUnitType;

/// <summary>
/// Deletes the type when unused.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (the units of the type).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DeleteUnitTypeHandler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<DeleteUnitTypeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteUnitTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (UnitTypeCatalog.CheckEditor(currentUser) is { } denied)
        {
            return denied;
        }

        var type = await db.UnitTypes.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (type is null)
        {
            return UnitTypeCatalog.NotFound();
        }

        // A suspended organization comes back with its units, so it counts too, and one being created gets its root unit of
        // the type its administrator chose (audit finding TEN-06).
        var used = await UnitTypeCatalog.CountOrganizationsBeingCreatedAsync(db, request.Id, cancellationToken)
            + (await across.ReadEveryEvenSuspendedAsync(organization => organization.OrganizationUnits.CountAsync(u => u.TypeId == request.Id, cancellationToken), cancellationToken)).Sum(static c => c.Value);
        if (used > 0)
        {
            return Error.Conflict(Texts.T("Тип «{0}» мають підрозділи ({1}). Спершу змініть їхній тип.", Texts.T(type.Name), used));
        }

        db.UnitTypes.Remove(type);
        audit.Add(AuditActions.UnitTypeDeleted, nameof(UnitType), type.Id.ToString(), $"Видалено тип {type.Code} «{type.Name}»");
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
