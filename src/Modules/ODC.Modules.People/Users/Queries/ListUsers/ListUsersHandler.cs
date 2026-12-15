using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUsers;

/// <summary>
/// Filters, sorts and pages the accounts; the shown position is the first one inside the scope.
/// </summary>
/// <param name="db">The master database (sign-in state of the accounts).</param>
/// <param name="organization">The organization's database (members and positions).</param>
/// <param name="catalog">The shared catalogs (role names).</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="directory">The user administration rules.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ListUsersHandler(MasterDbContext db, OrganizationDbContext organization, Catalog catalog, IAccessScope accessScope, UserDirectory directory, TimeProvider timeProvider)
    : IRequestHandler<ListUsersQuery, Result<PagedResult<UserListItemDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<UserListItemDto>>> HandleAsync(ListUsersQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (directory.CheckTaxNumberFilter(request.TaxNumber) is { } refused)
        {
            return refused;
        }

        var filter = request.Filter;
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.View, cancellationToken);
        var all = scope.IsCabinetWide;
        var units = UserDirectory.ScopeUnits(scope);
        var now = timeProvider.GetUtcNow();
        var users = await directory.FilterAsync(UserDirectory.InScope(organization.Members.AsNoTracking(), scope), filter, request.TaxNumber, cancellationToken);
        users = (filter.SortBy switch
        {
            "email" => users.OrderByDirection(static u => u.Email, filter.IsDescending),
            "lastSignIn" => users.OrderByDirection(static u => u.LastSignInAt, filter.IsDescending),
            _ => filter.IsDescending
                ? users.OrderByDescending(static u => u.LastName).ThenByDescending(static u => u.FirstName)
                : users.OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName),
        }).ThenById();

        // The shown position is picked once per row (one lateral join), not once per column, and only for the rows of the
        // page: the count and the paging see the members alone.
        var page = await users.ToPagedResultAsync(
            rows => rows
                .Select(u => new
                {
                    u.Id,
                    u.LastName,
                    u.FirstName,
                    u.MiddleName,
                    u.Email,
                    Shown = u.Positions
                        .Where(p => all || units.Contains(p.OrganizationUnitId))
                        .OrderByDescending(static p => p.IsPrimary)
                        .ThenBy(static p => p.Id)
                        .Select(static p => new { p.Title, p.RoleId, Unit = p.OrganizationUnit!.Name })
                        .FirstOrDefault(),
                    u.IsActive,
                    u.AwaitsActivation,
                    u.LastSignInAt,
                    u.PhotoId,
                })
                .Select(static u => new UserRow(
                    u.Id,
                    u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty),
                    u.Email,
                    u.Shown != null ? u.Shown.Title : null,
                    u.Shown != null ? (Guid?)u.Shown.RoleId : null,
                    u.Shown != null ? u.Shown.Unit : null,
                    u.IsActive,
                    u.AwaitsActivation,
                    u.LastSignInAt,
                    u.PhotoId)),
            filter,
            cancellationToken);

        // Two-factor and lockout state stay with the accounts in the master database.
        var ids = page.Items.Select(static u => u.Id).ToList();
        var accounts = await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(static u => new { u.Id, u.TwoFactorEnabled, u.LockoutEnd })
            .ToDictionaryAsync(static u => u.Id, cancellationToken);
        var roles = await catalog.GetRolesAsync(cancellationToken);
        return new PagedResult<UserListItemDto>(
            [
                .. page.Items.Select(u => new UserListItemDto(
                    u.Id,
                    u.Name,
                    u.Email,
                    StoredText.PositionTitle(u.Title, u.RoleId is { } role ? roles.GetValueOrDefault(role)?.Name : null),
                    u.Unit,
                    u.IsActive,
                    u.AwaitsActivation,
                    accounts.GetValueOrDefault(u.Id)?.TwoFactorEnabled ?? false,
                    accounts.GetValueOrDefault(u.Id)?.LockoutEnd > now,
                    u.LastSignInAt,
                    u.PhotoId)),
            ],
            page.Page,
            page.PageSize,
            page.TotalCount);
    }

    /// <summary>
    /// A row of the page before the account data of the master database is added.
    /// </summary>
    /// <param name="Id">The account.</param>
    /// <param name="Name">The full name.</param>
    /// <param name="Email">The e-mail.</param>
    /// <param name="Title">The official title of the shown position.</param>
    /// <param name="RoleId">The role of the shown position.</param>
    /// <param name="Unit">The unit of the shown position.</param>
    /// <param name="IsActive">Whether the account may sign in.</param>
    /// <param name="AwaitsActivation">Whether the account waits for activation.</param>
    /// <param name="LastSignInAt">The last sign-in.</param>
    /// <param name="PhotoId">The photo.</param>
    private sealed record UserRow(Guid Id, string Name, string Email, string? Title, Guid? RoleId, string? Unit, bool IsActive, bool AwaitsActivation, DateTimeOffset? LastSignInAt, Guid? PhotoId);
}
