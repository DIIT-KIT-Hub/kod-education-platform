using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// Builds the file and audits the export.
/// </summary>
/// <param name="db">The organization's database (members and positions).</param>
/// <param name="catalog">The shared catalogs (role codes).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="exports">Reads the list part by part and makes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportUsersHandler(
    OrganizationDbContext db,
    Catalog catalog,
    IAccessScope accessScope,
    UserDirectory directory,
    ReportExports exports,
    IAuditLogger audit) : IRequestHandler<ExportUsersQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportUsersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (directory.CheckTaxNumberFilter(request.TaxNumber) is { } refused)
        {
            return refused;
        }

        var people = 0;
        return await exports.MakeAsync(
            db,
            request.Format,
            "users",
            async (rows, token) =>
            {
                var read = await ReadAsync(request, rows, token);
                people = read.IsSuccess ? read.Value.Count : 0;
                return read.IsSuccess ? read.Value.Table : read.Error;
            },
            _ => audit.Add(AuditActions.UsersExported, details: $"Експортовано {people} користувачів ({request.Format})"),
            cancellationToken);
    }

    /// <summary>
    /// The name of a filter by the state.
    /// </summary>
    /// <param name="status">The filter.</param>
    /// <returns>The name, or <see langword="null"/> when every account is taken.</returns>
    private static string? NameOf(UserStatusFilter? status) => status switch
    {
        UserStatusFilter.Active => Texts.In("user-status", "Активні"),
        UserStatusFilter.Blocked => Texts.In("user-status", "Заблоковані"),
        UserStatusFilter.AwaitingActivation => Texts.In("user-status", "Очікують активації"),
        _ => null,
    };

    /// <summary>
    /// Reads the people of the file.
    /// </summary>
    /// <param name="request">The filters.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many people there are and their table, or why there is none.</returns>
    private async Task<Result<(int Count, ReportTable Table)>> ReadAsync(ExportUsersQuery request, ReportRows rows, CancellationToken cancellationToken)
    {
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Export, cancellationToken);
        var all = scope.IsCabinetWide;
        var units = UserDirectory.ScopeUnits(scope);
        var filtered = await directory.FilterAsync(UserDirectory.InScope(db.Members.AsNoTracking(), scope), request.Filter, request.TaxNumber, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);

        var people = 0;
        var keys = filtered.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).ThenBy(static u => u.Id).Select(static u => u.Id);
        var tooLong = await exports.ReadInPartsAsync(
            keys,
            request.Format,
            async (part, token) =>
            {
                people += part.Length;
                await AddAsync(part, all, units, roles, rows, token);
            },
            cancellationToken);
        if (tooLong is not null)
        {
            return tooLong;
        }

        // The unit is named only when somebody was found there: an identifier alone tells nothing.
        var filter = request.Filter;
        var unit = filter.UnitId is { } unitId && rows.Count > 0
            ? await db.OrganizationUnits.AsNoTracking().Where(u => u.Id == unitId).Select(static u => u.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var facts = new ReportFactList()
            .Add(Texts.T("Стан"), NameOf(filter.Status))
            .Add(Texts.T("Підрозділ"), filter.UnitId is null ? null : unit ?? Texts.T("обрано"))
            .Add(Texts.T("Роль"), filter.RoleId is { } roleId ? StoredText.Display(roles.GetValueOrDefault(roleId)?.Name) ?? Texts.T("обрано") : null)
            .AddSearch(filter.Search ?? request.TaxNumber)
            .Items;
        return (people, UserTable.Of(Texts.T("Користувачі"), rows, facts));
    }

    /// <summary>
    /// Adds the rows of some people in their order: one for each position, or one without any.
    /// </summary>
    /// <param name="ids">The people.</param>
    /// <param name="all">Whether every position is told.</param>
    /// <param name="units">The units whose positions are told otherwise.</param>
    /// <param name="roles">The roles.</param>
    /// <param name="rows">Takes the rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task AddAsync(Guid[] ids, bool all, IReadOnlyCollection<Guid> units, IReadOnlyDictionary<Guid, CatalogRole> roles, ReportRows rows, CancellationToken cancellationToken)
    {
        var users = await db.Members.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.LastName,
                u.FirstName,
                u.MiddleName,
                u.PhoneNumber,
                u.IsActive,
                Positions = u.Positions
                    .Where(p => all || units.Contains(p.OrganizationUnitId))
                    .OrderByDescending(static p => p.IsPrimary)
                    .Select(static p => new { UnitCode = p.OrganizationUnit!.Code, p.RoleId, p.Title })
                    .ToList(),
            })
            .ToDictionaryAsync(static u => u.Id, cancellationToken);
        foreach (var u in ids.Select(id => users[id]))
        {
            var status = u.IsActive ? "активний" : "заблокований";
            var person = new UserSheetRow(0, u.Email, u.LastName, u.FirstName, u.MiddleName, u.PhoneNumber, null, null, null, status);
            if (u.Positions.Count == 0)
            {
                rows.Add(UserTable.RowOf(person));
            }

            foreach (var p in u.Positions)
            {
                rows.Add(UserTable.RowOf(person with { UnitCode = p.UnitCode, RoleCode = roles.GetValueOrDefault(p.RoleId)?.Code, PositionTitle = p.Title }));
            }
        }
    }
}
