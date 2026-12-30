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
/// <param name="limits">How many rows a file takes.</param>
/// <param name="writer">Writes the file.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ExportUsersHandler(
    OrganizationDbContext db,
    Catalog catalog,
    IAccessScope accessScope,
    UserDirectory directory,
    ReportLimits limits,
    IReportWriter writer,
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

        // Everything is read first, at one moment; the file is written after the read ended.
        var max = limits.RowsOf(request.Format);
        var read = await ModelRules.InSnapshotAsync(db, token => ReadAsync(request, max, token), cancellationToken);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var (count, table) = read.Value;
        var file = await writer.WriteAsync(table, request.Format, "users", cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        audit.Add(AuditActions.UsersExported, details: $"Експортовано {count} користувачів ({request.Format})");
        await db.SaveChangesAsync(cancellationToken);
        return file;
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
    /// <param name="max">The most rows of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many people there are and their table, or why there is none.</returns>
    private async Task<Result<(int Count, ReportTable Table)>> ReadAsync(ExportUsersQuery request, int max, CancellationToken cancellationToken)
    {
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Export, cancellationToken);
        var all = scope.IsCabinetWide;
        var units = UserDirectory.ScopeUnits(scope);
        var filtered = await directory.FilterAsync(UserDirectory.InScope(db.Members.AsNoTracking(), scope), request.Filter, request.TaxNumber, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);

        // One person more than the file takes tells that there are too many, without counting them all.
        var users = await filtered
            .OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName).ThenBy(static u => u.Id)
            .Take(max + 1)
            .Select(u => new
            {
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
            .ToListAsync(cancellationToken);

        var rows = users.SelectMany(u =>
        {
            var status = u.IsActive ? "активний" : "заблокований";
            return u.Positions.Count == 0
                ? [new UserSheetRow(0, u.Email, u.LastName, u.FirstName, u.MiddleName, u.PhoneNumber, null, null, null, status)]
                : u.Positions.Select(p => new UserSheetRow(0, u.Email, u.LastName, u.FirstName, u.MiddleName, u.PhoneNumber, p.UnitCode, roles.GetValueOrDefault(p.RoleId)?.Code, p.Title, status));
        }).Take(max + 1).ToList();
        if (rows.Count > max)
        {
            return ReportRowLimits.TooLarge(max);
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
        return (users.Count, UserTable.Of(Texts.T("Користувачі"), rows, facts));
    }
}
