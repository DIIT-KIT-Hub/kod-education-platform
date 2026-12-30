using Microsoft.EntityFrameworkCore;

using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Services;

/// <summary>
/// What the slices of the saved routes share: whose a route is, its name and the limits.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">The shared document rules (who may take part).</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SavedRouteService(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, IAuditLogger audit)
{
    /// <summary>
    /// The lock of the limits of the routes (<see cref="CountLimits"/>), for everything that adds one: the owner's for their
    /// personal routes, nobody's for the shared ones.
    /// </summary>
    public const string LimitLock = "saved-routes";

    /// <summary>
    /// Gets a value indicating whether the current user keeps the shared routes: the base ones the organization offers to
    /// everyone who creates documents (<see cref="Permissions.Documents.ManageRoutes"/>).
    /// </summary>
    public bool MayShare => currentUser.Has(Permissions.Documents.ManageRoutes);

    /// <summary>
    /// The error of a route that does not exist for the user: another person's personal one too.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Маршрут не знайдено."));

    /// <summary>
    /// The error of a user who may not keep shared routes.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error CannotShare() => Error.Forbidden(Texts.T("Базові маршрути організації створюють і змінюють лише ті, хто має на це дозвіл."));

    /// <summary>
    /// Loads a route the current user may change: their own, or a shared one for whoever keeps the shared routes.
    /// </summary>
    /// <param name="id">The route.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The route with its signers, or the error.</returns>
    public async Task<Result<SavedRoute>> FindForChangeAsync(Guid id, CancellationToken cancellationToken)
    {
        var route = await db.SavedRoutes.Include(static r => r.Signers).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
        if (route is null || (!route.IsShared && route.OwnerId != currentUser.Id))
        {
            return NotFound();
        }

        return route.IsShared && !MayShare ? CannotShare() : route;
    }

    /// <summary>
    /// Checks what a route needs of the others and of its people: a free name and room in its list — the owner's
    /// personal routes or the shared ones —, and participants who may do what it asks of them.
    /// </summary>
    /// <param name="route">The route as it is going to be saved.</param>
    /// <param name="joins">Whether it is new in its list (a new route, or one just shared or taken back): then the caller's
    /// transaction, which saves it, holds the limit of the list.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAsync(SavedRoute route, bool joins, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (joins)
        {
            await CountLimits.LockAsync(db, LimitLock, route.IsShared ? null : route.OwnerId, cancellationToken);
        }

        var others = db.SavedRoutes.AsNoTracking().Where(r => r.Id != route.Id && r.IsShared == route.IsShared && (r.IsShared || r.OwnerId == route.OwnerId));
        var limit = route.IsShared ? SavedRoute.MaxShared : SavedRoute.MaxPersonal;
        if (joins && await others.CountAsync(cancellationToken) >= limit)
        {
            return Error.Validation(
                route.IsShared
                    ? Texts.T("В організації вже {0} базових маршрутів. Видаліть непотрібні, щоб додати новий.", limit)
                    : Texts.T("У Вас уже {0} збережених маршрутів. Видаліть непотрібні, щоб додати новий.", limit),
                "saved_route_limit");
        }

        if (await others.AnyAsync(r => r.Name == route.Name, cancellationToken))
        {
            return NameTaken();
        }

        return await desk.CheckParticipantsAsync([.. route.Signers.Select(static s => s.Place)], unitId: null, cancellationToken);
    }

    /// <summary>
    /// Saves the change with its audit entry; a name another request took meanwhile is refused like one taken before.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(SavedRoute route, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);
        Revisions.CountParts<SavedRoute, SavedRouteSigner>(db, route, static r => r.Name);
        audit.Add(auditAction, nameof(SavedRoute), route.Id.ToString(), $"«{route.Name}»");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, SavedRouteConfiguration.PersonalNameIndex)
            || DatabaseErrors.IsUniqueViolation(exception, SavedRouteConfiguration.SharedNameIndex))
        {
            return NameTaken();
        }
    }

    /// <summary>
    /// The error of a name another route of the same list has.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NameTaken() => Error.Conflict(Texts.T("Маршрут із такою назвою вже є. Вкажіть іншу назву."), "saved_route_name_taken");
}
