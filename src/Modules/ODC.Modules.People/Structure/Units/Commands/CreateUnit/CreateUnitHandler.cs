using ODC.Modules.People.Structure.Units.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.Units.Commands.CreateUnit;

/// <summary>
/// Validates, checks the scope and saves the unit. A unit at the top level is a new organization, so it needs a fresh
/// confirmation with a second factor like every other step of an organization's life (review SF-2).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="provisioning">Creates organizations (a unit at the top level is a new organization with its own database).</param>
/// <param name="stepUp">Tells whether the person confirmed lately that it is them.</param>
internal sealed class CreateUnitHandler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IAuditLogger audit, IOrganizationProvisioning provisioning, IStepUp stepUp) : IRequestHandler<CreateUnitCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateUnitCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = request.Unit;
        if (await UnitTree.ValidateAsync(db, catalog, null, data, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Structure.Manage, cancellationToken);
        if (data.ParentId is not { } parentId)
        {
            if (!scope.IsCabinetWide)
            {
                return Error.Forbidden(Texts.T("Організації верхнього рівня створює й переміщує лише адміністратор усіх організацій. Оберіть батьківський підрозділ у своїй організації."));
            }

            // The structure of a new organization is made in the background: its code of the state register is entered on its page.
            if (!string.IsNullOrWhiteSpace(data.Edrpou))
            {
                return Error.Validation(Texts.T("Код ЄДРПОУ нової організації вкажіть на її сторінці, коли організацію буде створено."));
            }

            if (await stepUp.RefusalAsync(cancellationToken) is { } unconfirmed)
            {
                return unconfirmed;
            }

            audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), null, $"Створюється організація {data.Code} «{data.Name}»", AuditTrail.Platform);
            return await DomainErrors.RunGuardedAsync(() => provisioning.CreateAsync(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder, cancellationToken));
        }
        else if (!scope.Contains(parentId))
        {
            return Error.Forbidden(Texts.T(UnitTree.OutsideScopeMessage));
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var unit = new OrganizationUnit(data.Code, data.Name, data.TypeId, data.ParentId);
            unit.Update(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder);
            unit.SetActive(data.IsActive!.Value);
            unit.SetEdrpou(data.Edrpou);
            db.OrganizationUnits.Add(unit);
            audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"Створено {unit.Code} «{unit.Name}»");
            if (unit.Edrpou is { } edrpou)
            {
                audit.Add(AuditActions.OrganizationCodeChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"{unit.Code} «{unit.Name}»: код ЄДРПОУ {edrpou}");
            }

            await db.SaveChangesAsync(cancellationToken);
            return unit.Id;
        });
    }
}
