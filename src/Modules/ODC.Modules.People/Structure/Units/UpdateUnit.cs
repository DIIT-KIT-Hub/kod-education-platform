using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Kernel;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.Units;

/// <summary>
/// Replaces a unit: renames, retypes, moves (never under its own descendants) or deactivates it, within the
/// organizations the current user manages.
/// </summary>
public static class UpdateUnit
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The unit.</param>
    /// <param name="Unit">The new data.</param>
    [RequirePermission(Permissions.Structure.Manage)]
    public sealed record Command(Guid Id, SaveUnitCommand Unit) : ICommand<Result>;

    /// <summary>
    /// Validates, checks the scope and saves the unit.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="catalog">The shared catalogs (unit types).</param>
    /// <param name="accessScope">The administration scopes.</param>
    /// <param name="audit">The audit logger.</param>
    /// <param name="provisioning">Keeps the registry of organizations in line with their root units.</param>
    internal sealed class Handler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IAuditLogger audit, IOrganizationProvisioning provisioning) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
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

            if (await UnitTree.ValidateAsync(db, catalog, id, data, cancellationToken) is { } invalid)
            {
                return invalid;
            }

            // The root is the organization (its own database): it stays at the top, and nothing else gets there.
            if ((unit.ParentId is null) != (data.ParentId is null))
            {
                return Error.Validation(Texts.T("Організація лишається на верхньому рівні, а підрозділ — у своїй організації: кожна організація має власну базу даних."));
            }

            if (data.ParentId != unit.ParentId)
            {
                if (data.ParentId is not { } parentId)
                {
                    if (!scope.IsCabinetWide)
                    {
                        return Error.Forbidden(Texts.T(UnitTree.TopLevelMessage));
                    }
                }
                else if (!scope.Contains(parentId))
                {
                    return Error.Forbidden(Texts.T(UnitTree.OutsideScopeMessage));
                }
            }

            // Turning an organization into an ordinary unit merges it into the organization above and widens the scope
            // of its staff.
            if (!scope.IsCabinetWide
                && (await catalog.UnitTypesAsync(cancellationToken)).GetValueOrDefault(unit.TypeId)?.IsOrganization == true
                && (await catalog.UnitTypesAsync(cancellationToken)).GetValueOrDefault(data.TypeId)?.IsOrganization != true)
            {
                return Error.Forbidden(Texts.T("Перетворити організацію на звичайний підрозділ може лише адміністратор усіх організацій: це змінює межі організацій і права їхніх працівників."));
            }

            // An organization's code names it in every address (/o/{code}) and in the registry of all organizations: only a
            // platform administrator changes it.
            var root = unit.ParentId is null;
            if (root && !scope.IsCabinetWide && !string.Equals(unit.Code, data.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return Error.Forbidden(Texts.T("Код організації змінює лише адміністратор усіх організацій: за ним працюють адреси та реєстр організацій."));
            }

            var links = await db.OrganizationUnits.AsNoTracking().Select(static u => new { u.Id, u.ParentId }).ToListAsync(cancellationToken);
            var descendants = OrganizationTree.WithDescendants(links.Select(static l => (l.Id, l.ParentId)), [id]);
            descendants.Remove(id);

            return await DomainErrors.GuardAsync(async () =>
            {
                unit.Update(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder);
                unit.MoveTo(data.ParentId, descendants);
                unit.SetActive(data.IsActive);
                audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"Змінено {unit.Code} «{unit.Name}»");

                // The registry first: it refuses a code another organization has, before the root unit takes it.
                if (root && await provisioning.RenameAsync(unit.Id, unit.Code, unit.Name, unit.ShortName, cancellationToken) is { IsSuccess: false } renamed)
                {
                    return renamed;
                }

                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            });
        }
    }

    /// <summary>
    /// <c>PUT /api/v1/organization-units/{id}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapPut("{id:guid}", HandleAsync).RequirePermission(Permissions.Structure.Manage);

        /// <summary>
        /// Replaces a unit.
        /// </summary>
        /// <param name="id">The identifier.</param>
        /// <param name="unit">The unit.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            Guid id,
            SaveUnitCommand unit,
            IRequestHandler<Command, Result> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(id, unit), cancellationToken)).ToNoContent();
    }
}
