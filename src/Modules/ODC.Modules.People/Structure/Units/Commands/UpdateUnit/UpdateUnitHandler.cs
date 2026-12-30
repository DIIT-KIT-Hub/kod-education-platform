using Microsoft.EntityFrameworkCore;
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

namespace ODC.Modules.People.Structure.Units.Commands.UpdateUnit;

/// <summary>
/// Validates, checks the scope and saves the unit. The root unit is the organization itself — its code is in every address,
/// its name in the registry —, so changing it needs a fresh confirmation with a second factor (review SF-2).
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (unit types).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="provisioning">Keeps the registry of organizations in line with their root units.</param>
/// <param name="stepUp">Tells whether the person confirmed lately that it is them.</param>
internal sealed class UpdateUnitHandler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IAuditLogger audit, IOrganizationProvisioning provisioning, IStepUp stepUp) : IRequestHandler<UpdateUnitCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateUnitCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (id, data) = (request.Id, request.Unit);
        var unit = await db.OrganizationUnits.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (unit is null)
        {
            return UnitTree.NotFound();
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Structure.Manage, cancellationToken);
        if (!scope.Contains(id))
        {
            return Error.Forbidden(Texts.T(UnitTree.OutsideScopeMessage));
        }

        if (Revisions.IsStale(request.Revision, Revisions.Of(db, unit)))
        {
            return Error.Concurrency();
        }

        if (await UnitTree.ValidateAsync(db, catalog, id, data, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        // The root is the organization (its own database): it stays at the top, and nothing else gets there.
        if ((unit.ParentId is null) != (data.ParentId is null))
        {
            return Error.Validation(Texts.T("Організація лишається на верхньому рівні, а підрозділ — у своїй організації: кожна організація має власну базу даних."));
        }

        // A unit that moves (never to the top: see above) moves only within the scope.
        if (data.ParentId is { } parentId && parentId != unit.ParentId && !scope.Contains(parentId))
        {
            return Error.Forbidden(Texts.T(UnitTree.OutsideScopeMessage));
        }

        // Turning an organization into an ordinary unit merges it into the organization above and widens the scope
        // of its staff.
        if (!scope.IsCabinetWide
            && (await catalog.GetUnitTypesAsync(cancellationToken)).GetValueOrDefault(unit.TypeId)?.IsOrganization == true
            && (await catalog.GetUnitTypesAsync(cancellationToken)).GetValueOrDefault(data.TypeId)?.IsOrganization != true)
        {
            return Error.Forbidden(Texts.T("Перетворити організацію на звичайний підрозділ може лише адміністратор усіх організацій: це змінює межі організацій і права їхніх працівників."));
        }

        // An organization's code names it in every address (/o/{code}) and in the registry of all organizations: only a
        // platform administrator changes it.
        var root = unit.ParentId is null;
        if (root && !scope.IsCabinetWide && !string.Equals(unit.Code, data.Code.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Error.Forbidden(Texts.T("Код організації змінює лише адміністратор усіх організацій: від коду залежать адреси сторінок і реєстр організацій."));
        }

        if (root && await stepUp.RefusalAsync(cancellationToken) is { } unconfirmed)
        {
            return unconfirmed;
        }

        var links = await db.OrganizationUnits.AsNoTracking().Select(static u => new { u.Id, u.ParentId }).ToListAsync(cancellationToken);
        var descendants = OrganizationTree.WithDescendants(links.Select(static l => (l.Id, l.ParentId)), [id]);
        descendants.Remove(id);
        var isOrganization = (await catalog.GetUnitTypesAsync(cancellationToken)).GetValueOrDefault(data.TypeId)?.IsOrganization == true;

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            unit.Update(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder);
            unit.MoveTo(data.ParentId, descendants);
            unit.SetActive(data.IsActive!.Value);
            audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"Змінено {unit.Code} «{unit.Name}»");
            ChangeEdrpou(unit, isOrganization, data.Edrpou);

            // The registry first: it refuses a code another organization has, before the root unit takes it.
            if (root && await provisioning.RenameAsync(unit.Id, unit.Code, unit.Name, unit.ShortName, cancellationToken) is { IsSuccess: false } renamed)
            {
                return renamed;
            }

            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }

    /// <summary>
    /// Changes the code of the state register: left out of the request it stays, and a unit that stops being an organization
    /// loses it. The seal put on the documents of the organization must be one of this code, so a change has an audit entry
    /// of its own.
    /// </summary>
    /// <param name="unit">The unit.</param>
    /// <param name="isOrganization">Whether it is an organization now.</param>
    /// <param name="edrpou">The typed code.</param>
    private void ChangeEdrpou(OrganizationUnit unit, bool isOrganization, string? edrpou)
    {
        var former = unit.Edrpou;
        if (!isOrganization)
        {
            unit.SetEdrpou(null);
        }
        else if (edrpou is not null)
        {
            unit.SetEdrpou(edrpou);
        }

        if (!string.Equals(former, unit.Edrpou, StringComparison.Ordinal))
        {
            audit.Add(AuditActions.OrganizationCodeChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"{unit.Code} «{unit.Name}»: код ЄДРПОУ {former ?? "—"} → {unit.Edrpou ?? "—"}");
        }
    }
}
