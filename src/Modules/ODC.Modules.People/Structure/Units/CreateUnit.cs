using Microsoft.AspNetCore.Http.HttpResults;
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
/// Creates a unit inside an organization the current user manages (top-level organizations: cabinet-wide
/// administrators only).
/// </summary>
public static class CreateUnit
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Unit">The new unit.</param>
    [RequirePermission(Permissions.Structure.Manage)]
    public sealed record Command(SaveUnitCommand Unit) : ICommand<Result<Guid>>;

    /// <summary>
    /// Validates, checks the scope and saves the unit.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="catalog">The shared catalogs (unit types).</param>
    /// <param name="accessScope">The administration scopes.</param>
    /// <param name="audit">The audit logger.</param>
    /// <param name="provisioning">Creates organizations (a unit at the top level is a new organization with its own database).</param>
    internal sealed class Handler(OrganizationDbContext db, Catalog catalog, IAccessScope accessScope, IAuditLogger audit, IOrganizationProvisioning provisioning) : IRequestHandler<Command, Result<Guid>>
    {
        /// <inheritdoc />
        public async Task<Result<Guid>> HandleAsync(Command request, CancellationToken cancellationToken)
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
                    return Error.Forbidden(Texts.T(UnitTree.TopLevelMessage));
                }

                audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), null, $"Створено організацію {data.Code} «{data.Name}»", AuditTrail.Platform);
                return await DomainErrors.GuardAsync(() => provisioning.CreateAsync(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder, cancellationToken));
            }
            else if (!scope.Contains(parentId))
            {
                return Error.Forbidden(Texts.T(UnitTree.OutsideScopeMessage));
            }

            return await DomainErrors.GuardAsync<Guid>(async () =>
            {
                var unit = new OrganizationUnit(data.Code, data.Name, data.TypeId, data.ParentId);
                unit.Update(data.Code, data.Name, data.ShortName, data.TypeId, data.SortOrder);
                unit.SetActive(data.IsActive);
                db.OrganizationUnits.Add(unit);
                audit.Add(AuditActions.UnitChanged, nameof(OrganizationUnit), unit.Id.ToString(), $"Створено {unit.Code} «{unit.Name}»");
                await db.SaveChangesAsync(cancellationToken);
                return unit.Id;
            });
        }
    }

    /// <summary>
    /// <c>POST /api/v1/organization-units</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapUnits().MapPost(string.Empty, HandleAsync).RequirePermission(Permissions.Structure.Manage);

        /// <summary>
        /// Creates a unit.
        /// </summary>
        /// <param name="unit">The unit.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>201 with the new identifier.</returns>
        private static async Task<Results<Created<CreatedId>, ProblemHttpResult>> HandleAsync(
            SaveUnitCommand unit,
            IRequestHandler<Command, Result<Guid>> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(unit), cancellationToken)).ToCreated(static id => $"{ApiEndpoints.Base}/organization-units/{id}");
    }
}
