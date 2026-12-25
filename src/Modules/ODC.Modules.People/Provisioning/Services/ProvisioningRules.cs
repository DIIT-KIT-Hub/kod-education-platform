using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Provisioning.Services;

/// <summary>
/// What a provisioning connection may touch. Nobody stands behind its token, so it may do less than any administrator, and
/// what it may do is asked again before every change: an account given more since is out of its reach from then on.
/// </summary>
/// <param name="organization">The organization's database.</param>
/// <param name="catalog">The roles.</param>
/// <param name="context">The organization of the unit of work.</param>
/// <param name="directory">The rules of user administration.</param>
/// <param name="guards">Counts the refused addresses.</param>
/// <param name="limits">How many of them a day.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class ProvisioningRules(
    OrganizationDbContext organization,
    Catalog catalog,
    OrganizationContext context,
    UserDirectory directory,
    SignInGuardStore guards,
    IOptions<RateLimitOptions> limits,
    IAuditLogger audit)
{
    /// <summary>
    /// The permissions over people: with one of them a connection would make an administrator.
    /// </summary>
    private static readonly HashSet<string> OverPeople = new(StringComparer.Ordinal)
    {
        Permissions.Users.Manage,
        Permissions.Users.Import,
        Permissions.Users.Security,
    };

    /// <summary>
    /// Whether a connection may give a role with these permissions.
    /// </summary>
    /// <param name="permissions">The permissions.</param>
    /// <returns><see langword="false"/> when one reaches beyond the organization or administers people.</returns>
    public static bool IsAllowed(IEnumerable<string> permissions)
        => !permissions.Any(static p => OrganizationPermissions.PlatformWide.Contains(p) || OverPeople.Contains(p));

    /// <summary>
    /// The one refusal of an address or an external identifier that cannot be used, whoever has it.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Taken()
        => Error.Conflict(Texts.T("Обліковий запис із такою адресою або зовнішнім ідентифікатором створити чи змінити не можна."), ProvisioningCodes.Uniqueness);

    /// <summary>
    /// Whether the unit and the role a connection gives are there and may be given.
    /// </summary>
    /// <param name="unitId">The unit.</param>
    /// <param name="roleId">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckTargetAsync(Guid unitId, Guid roleId, CancellationToken cancellationToken)
    {
        var role = (await catalog.GetRolesAsync(cancellationToken)).GetValueOrDefault(roleId);
        return role is { IsAdministrator: false } && IsAllowed(role.Permissions) && await organization.OrganizationUnits.AnyAsync(u => u.Id == unitId, cancellationToken)
            ? null
            : Error.Conflict(Texts.T("Підрозділу або ролі цього з'єднання вже немає, або роль дає права, яких з'єднання не може надавати. Створіть нове з'єднання."), ProvisioningCodes.Target);
    }

    /// <summary>
    /// Whether a connection may change an account: it works in the connection's organization alone and holds nothing the role
    /// the connection gave does not grant. The positions and the individual permissions themselves are read, so a blocked
    /// account counts with all it would hold again.
    /// </summary>
    /// <param name="mark">The mark of the account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckReachAsync(ProvisionedAccount mark, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mark);
        var id = mark.UserId;
        var roles = await catalog.GetRolesAsync(cancellationToken);
        if (roles.GetValueOrDefault(mark.RoleId) is not { IsAdministrator: false } given
            || !IsAllowed(given.Permissions)
            || (await directory.GetAccountsWorkingElsewhereAsync([id], cancellationToken)).Count > 0)
        {
            return Protected();
        }

        var positions = await organization.StaffPositions.AsNoTracking()
            .Where(p => p.UserId == id)
            .Select(static p => new { p.OrganizationUnitId, p.RoleId })
            .ToListAsync(cancellationToken);
        var granted = await organization.UserPermissionOverrides.AsNoTracking()
            .Where(o => o.UserId == id && o.ClaimType == PermissionClaimTypes.Permission)
            .Select(static o => o.ClaimValue)
            .ToListAsync(cancellationToken);

        // Nested organizations share a database: a position outside the connection's own is another organization's.
        var hierarchy = await UnitHierarchy.LoadAsync(organization, catalog, cancellationToken);
        var own = hierarchy.WithDescendants([hierarchy.OrganizationOf(mark.OrganizationUnitId)]);
        var within = positions.TrueForAll(p => own.Contains(p.OrganizationUnitId) && roles.GetValueOrDefault(p.RoleId) is { IsAdministrator: false } held && held.Permissions.IsSubsetOf(given.Permissions));
        return within && granted.TrueForAll(given.Grants) ? null : Protected();
    }

    /// <summary>
    /// Whether the connection used up its day's budget of refused addresses: then it is refused every new one alike.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAddressesAsync(Guid connectionId, CancellationToken cancellationToken)
        => await guards.LockedUntilAsync(SignInGuardStore.ForeignAddressesKey(connectionId), cancellationToken) is null ? null : TooMany();

    /// <summary>
    /// Refuses an address somebody else has. The connection is told the same whoever it is; one of a person who does not work
    /// here is counted and audited in the platform's trail like an administrator's (audit finding TEN-05), never named.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="holder">The account with the address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal.</returns>
    public async Task<Error> RefuseAddressAsync(ProvisioningSourceDto source, User holder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(holder);
        var id = holder.Id;
        if (await organization.StaffPositions.AnyAsync(p => p.UserId == id, cancellationToken))
        {
            return Taken();
        }

        // The guard locks at its threshold: the one past the limit locks it and is not answered any more.
        var day = TimeSpan.FromDays(1);
        var reservation = await guards.ReserveAsync(SignInGuardStore.ForeignAddressesKey(source.ConnectionId), new SignInGuardLimits(limits.Value.ForeignAddresses + 1, day, day), cancellationToken);
        var passed = !reservation.Allowed || reservation.Locks;
        await audit.WriteAsync(
            AuditActions.UserAddressesRefused,
            null,
            source.ConnectionName,
            $"З'єднання SCIM {source.ConnectionId} в організації {context.Require().Code}: адреса належить обліковому запису поза організацією{(passed ? "; денний ліміт вичерпано" : string.Empty)}",
            cancellationToken);
        return passed ? TooMany() : Taken();
    }

    /// <summary>
    /// The one refusal of an account out of the connection's reach.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Protected()
        => new(ProvisioningCodes.Protected, Texts.T("Цей обліковий запис змінюють лише адміністратори кабінету."), ErrorType.Forbidden);

    /// <summary>
    /// The refusal once the budget is used up.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error TooMany()
        => new(AccountAddresses.TooManyCode, Texts.T("За останню добу забагато адрес не вдалося використати. Спробуйте завтра або зверніться до адміністратора платформи."), ErrorType.TooManyRequests);
}
