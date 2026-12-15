using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// Builds the file.
/// </summary>
/// <param name="db">The organization's database (members and positions).</param>
/// <param name="catalog">The shared catalogs (role codes).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="spreadsheet">Writes the file.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ExportUsersHandler(
    OrganizationDbContext db,
    Catalog catalog,
    IAccessScope accessScope,
    IUserSpreadsheet spreadsheet,
    UserDirectory directory,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<ExportUsersQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(ExportUsersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (directory.CheckTaxNumberFilter(request.TaxNumber) is { } refused)
        {
            return refused;
        }

        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Export, cancellationToken);
        var all = scope.IsCabinetWide;
        var units = UserDirectory.ScopeUnits(scope);
        var filtered = await directory.FilterAsync(UserDirectory.InScope(db.Members.AsNoTracking(), scope), request.Filter, request.TaxNumber, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        var users = await filtered
            .OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName)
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
        });

        var content = spreadsheet.Write(rows, request.Format);
        audit.Add(AuditActions.UsersExported, details: $"Експортовано {users.Count} користувачів ({request.Format})");
        await db.SaveChangesAsync(cancellationToken);
        return UserDirectory.ToFile(content, $"users-{timeProvider.GetUtcNow():yyyyMMdd-HHmm}", request.Format);
    }
}
