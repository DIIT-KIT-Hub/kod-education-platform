using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Structure.UnitTypes.Services;

/// <summary>
/// Rules and queries shared by the unit type slices. The catalog is shared by every organization of the cabinet.
/// </summary>
internal static class UnitTypeCatalog
{
    /// <summary>
    /// The error of a missing type.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Тип підрозділу не знайдено."));

    /// <summary>
    /// Checks that the current user may change the catalog: besides managing the structure, it takes the
    /// administration of all organizations.
    /// </summary>
    /// <param name="currentUser">The current user.</param>
    /// <returns>The error, or <see langword="null"/> when allowed.</returns>
    public static Error? CheckEditor(ICurrentUser currentUser)
        => currentUser.Has(Permissions.Structure.Manage) && currentUser.Has(Permissions.Administration.AllOrganizations)
            ? null
            : Error.Forbidden(Texts.T("Каталог типів підрозділів спільний для всіх організацій кабінету, тому змінювати його може лише адміністратор усіх організацій."));

    /// <summary>
    /// Projects the types with their usage in display order. The id filter goes before the projection: EF Core cannot
    /// translate a filter on a property of the projected record.
    /// </summary>
    /// <param name="db">The master database (the catalog).</param>
    /// <param name="across">Reads every organization (the units of each type).</param>
    /// <param name="id">The type to load, or <see langword="null"/> for all of them.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The types.</returns>
    public static async Task<List<UnitTypeItemDto>> ListItemsAsync(MasterDbContext db, IAcrossOrganizations across, Guid? id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(across);
        var types = await db.UnitTypes
            .AsNoTracking()
            .Where(t => id == null || t.Id == id)
            .OrderBy(static t => t.SortOrder)
            .ThenBy(static t => t.Name)
            .Select(static t => new UnitTypeItemDto(t.Id, t.Code, t.Name, t.Description, t.Icon, t.IsOrganization, t.SortOrder, 0, Revisions.Of(EF.Property<uint>(t, Revisions.Version))))
            .ToListAsync(cancellationToken);
        var ids = types.Select(static t => t.Id).ToList();
        var counts = await across.ReadEveryAsync(
            organization => organization.OrganizationUnits
                .Where(u => ids.Contains(u.TypeId))
                .GroupBy(static u => u.TypeId)
                .Select(static g => new { g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken),
            cancellationToken);
        var usage = counts.SelectMany(static c => c.Value).GroupBy(static c => c.Key).ToDictionary(static g => g.Key, static g => g.Sum(static c => c.Count));
        return [.. types.Select(t => t with { UnitCount = usage.GetValueOrDefault(t.Id) })];
    }

    /// <summary>
    /// Counts the organizations being created whose root unit will have the type: their databases do not hold it yet.
    /// </summary>
    /// <param name="db">The master database (the registry).</param>
    /// <param name="id">The type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The organizations.</returns>
    public static Task<int> CountOrganizationsBeingCreatedAsync(MasterDbContext db, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Organizations.CountAsync(o => o.State == OrganizationState.Creating && o.RootTypeId == id, cancellationToken);
    }

    /// <summary>
    /// Checks that a type may start or stop marking organizations (audit finding TEN-06). The flag draws the boundaries the
    /// administrators of an organization work within (<see cref="UnitHierarchy"/>), so changing it on a type in use would
    /// silently move them for every unit of the type at once: without it a nested organization would fall under the
    /// administrators of the one above, with it a department would leave them. Every organization is read, the suspended
    /// ones too; the type is changed only while no unit has it.
    /// </summary>
    /// <param name="db">The master database (the registry).</param>
    /// <param name="across">Reads every organization (the units of the type).</param>
    /// <param name="id">The type.</param>
    /// <param name="marks">Whether the type is to mark organizations.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public static async Task<Error?> CheckOrganizationFlagAsync(MasterDbContext db, IAcrossOrganizations across, Guid id, bool marks, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(across);
        var units = (await across.ReadEveryEvenSuspendedAsync(
                async organization => new
                {
                    Roots = await organization.OrganizationUnits.CountAsync(u => u.TypeId == id && u.ParentId == null, cancellationToken),
                    Nested = await organization.OrganizationUnits.CountAsync(u => u.TypeId == id && u.ParentId != null, cancellationToken),
                },
                cancellationToken))
            .ConvertAll(static u => u.Value);
        if (units.Sum(static u => u.Roots) + await CountOrganizationsBeingCreatedAsync(db, id, cancellationToken) > 0)
        {
            return Error.Conflict(Texts.T("Цей тип мають організації верхнього рівня, тому він має лишатися організацією. Спершу змініть їхній тип або вкладіть їх в іншу організацію."));
        }

        var nested = units.Sum(static u => u.Nested);
        if (nested == 0)
        {
            return null;
        }

        return marks
            ? Error.Conflict(Texts.T("Цей тип уже мають підрозділи ({0}). Якщо позначити його організацією, кожен із них вийде з-під керування адміністраторів своєї організації. Створіть окремий тип або спершу змініть тип цих підрозділів.", nested))
            : Error.Conflict(Texts.T("Цей тип мають вкладені організації ({0}). Якщо зняти позначку, ними керуватимуть адміністратори організації вищого рівня. Спершу змініть тип цих підрозділів.", nested));
    }

    /// <summary>
    /// Validates the uniqueness of the code and the name.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="id">The type being updated, <see langword="null"/> when creating.</param>
    /// <param name="type">The new data.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public static async Task<Error?> ValidateAsync(MasterDbContext db, Guid? id, UnitTypeFormDto type, CancellationToken cancellationToken)
    {
        var code = type.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (await db.UnitTypes.AnyAsync(t => t.Code == code && t.Id != id, cancellationToken))
        {
            return Error.Conflict(Texts.T("Тип із кодом «{0}» вже існує.", code));
        }

        var name = type.Name?.Trim() ?? string.Empty;
        return await db.UnitTypes.AnyAsync(t => t.Name == name && t.Id != id, cancellationToken)
            ? Error.Conflict(Texts.T("Тип «{0}» вже існує.", name))
            : null;
    }
}
