using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Infrastructure.Tenancy;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Structure.UnitTypes;

/// <summary>
/// Deletes a unit type that no unit uses.
/// </summary>
public static class DeleteUnitType
{
    /// <summary>
    /// The request.
    /// </summary>
    /// <param name="Id">The type.</param>
    [RequirePermission(Permissions.Structure.Manage)]
    public sealed record Command(Guid Id) : ICommand<Result>;

    /// <summary>
    /// Deletes the type when unused.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="across">Reads every organization (the units of the type).</param>
    /// <param name="currentUser">The current user.</param>
    /// <param name="audit">The audit logger.</param>
    internal sealed class Handler(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, IAuditLogger audit) : IRequestHandler<Command, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(Command request, CancellationToken cancellationToken)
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

            var used = (await across.EveryCompleteAsync(organization => organization.OrganizationUnits.CountAsync(u => u.TypeId == request.Id, cancellationToken), cancellationToken)).Sum(static c => c.Value);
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

    /// <summary>
    /// <c>DELETE /api/v1/unit-types/{id}</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapUnitTypes().MapDelete("{id:guid}", HandleAsync);

        /// <summary>
        /// Deletes a unit type that no unit uses.
        /// </summary>
        /// <param name="id">The identifier.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(Guid id, IRequestHandler<Command, Result> handler, CancellationToken cancellationToken)
            => (await handler.HandleAsync(new Command(id), cancellationToken)).ToNoContent();
    }
}
