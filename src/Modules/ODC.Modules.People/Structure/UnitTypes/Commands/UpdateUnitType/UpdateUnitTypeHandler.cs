using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Structure.UnitTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Commands.UpdateUnitType;

/// <summary>
/// Validates and saves the type.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="across">Reads every organization (the units of the type).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class UpdateUnitTypeHandler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<UpdateUnitTypeCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateUnitTypeCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = request.Type;
        if (UnitTypeCatalog.CheckEditor(currentUser) is { } denied)
        {
            return denied;
        }

        var type = await db.UnitTypes.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (type is null)
        {
            return UnitTypeCatalog.NotFound();
        }

        if (await UnitTypeCatalog.ValidateAsync(db, request.Id, data, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        if (type.IsOrganization && !data.IsOrganization
            && (await across.ReadEveryCompleteAsync(organization => organization.OrganizationUnits.AnyAsync(u => u.TypeId == request.Id && u.ParentId == null, cancellationToken), cancellationToken)).Exists(static p => p.Value))
        {
            return Error.Conflict(Texts.T("Цей тип мають організації верхнього рівня, тому він має лишатися організацією. Спершу змініть їхній тип або вкладіть їх в іншу організацію."));
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            type.Update(data.Code, data.Name, data.Description, data.Icon, data.IsOrganization, data.SortOrder);
            audit.Add(AuditActions.UnitTypeChanged, nameof(UnitType), type.Id.ToString(), $"Змінено тип {type.Code} «{type.Name}»");
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
