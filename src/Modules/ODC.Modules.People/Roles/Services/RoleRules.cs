using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Roles.Services;

/// <summary>
/// Rules shared by the role slices.
/// </summary>
internal static class RoleRules
{
    /// <summary>
    /// The route group of the role endpoints (role managers only; the permission is cabinet-wide).
    /// </summary>
    /// <param name="api">The API group.</param>
    /// <returns>The group <c>/api/v1/roles</c>.</returns>
    public static RouteGroupBuilder MapRoles(this IEndpointRouteBuilder api)
        => api.MapGroup("roles").RequirePermission(Permissions.Roles.Manage).WithTags("Roles");

    /// <summary>
    /// The error of a missing role.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Роль не знайдено."));

    /// <summary>
    /// The error of a name another role has.
    /// </summary>
    /// <param name="name">The requested name.</param>
    /// <returns>The error.</returns>
    public static Error NameTaken(string name) => Error.Conflict(Texts.T("Роль із назвою «{0}» вже існує.", name.Trim()));

    /// <summary>
    /// The error of a code another role has.
    /// </summary>
    /// <param name="code">The requested code.</param>
    /// <returns>The error.</returns>
    public static Error CodeTaken(string code) => Error.Conflict(Texts.T("Роль із кодом «{0}» вже існує.", code));

    /// <summary>
    /// Saves a created or changed role. The checks before the save cannot see a role another request is saving at the
    /// same moment; the unique indexes refuse the second one, and it is answered with the same conflict as the check
    /// (review I8.3).
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="role">The role being saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The conflict, or <see langword="null"/> when saved.</returns>
    public static async Task<Error?> SaveAsync(MasterDbContext db, Role role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(role);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, Role.NameIndex))
        {
            return NameTaken(role.Name);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, Role.CodeIndex))
        {
            return CodeTaken(role.Code);
        }
    }

    /// <summary>
    /// Determines whether another role already has the name (names are unique, like Identity role names).
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="name">The requested name.</param>
    /// <param name="exceptId">The role being edited.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the name is taken.</returns>
    public static async Task<bool> IsNameTakenAsync(MasterDbContext db, string? name, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var normalized = Role.NormalizeName(name);
        return await db.Roles.AnyAsync(r => r.NormalizedName == normalized && r.Id != exceptId, cancellationToken);
    }
}
