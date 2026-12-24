using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// The held lock of the rule of <see cref="PlatformAdministrators"/>: decides whether a change leaves somebody to
/// administer the platform, and keeps every other such change waiting until it is disposed.
/// </summary>
public sealed class PlatformAdministratorsHold : IAsyncDisposable
{
    /// <summary>
    /// Creates the scopes the rule is decided in.
    /// </summary>
    private readonly IServiceScopeFactory _scopes;

    /// <summary>
    /// The lock all servers share.
    /// </summary>
    private readonly MasterLock _lock;

    /// <summary>
    /// The turn of this server's requests, given back with the lock.
    /// </summary>
    private readonly SemaphoreSlim _turn;

    /// <summary>
    /// Whether the hold was given back already.
    /// </summary>
    private bool _released;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformAdministratorsHold"/> class.
    /// </summary>
    /// <param name="scopes">Creates the scopes.</param>
    /// <param name="taken">The lock taken.</param>
    /// <param name="turn">The turn taken.</param>
    internal PlatformAdministratorsHold(IServiceScopeFactory scopes, MasterLock taken, SemaphoreSlim turn)
    {
        _scopes = scopes;
        _lock = taken;
        _turn = turn;
    }

    /// <summary>
    /// Checks that somebody can administer the platform after a change. The roles, the accounts and the organizations are
    /// read from the master database and the positions with the individual permissions from the organizations' databases,
    /// never from a cache, as the server (the person asking may see less). The organizations are read until one shows an
    /// administrator who stays, so the ordinary answer needs one or two of them. A platform nobody administers already is
    /// no reason to refuse: the change takes nobody away.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the refusal (<see cref="PlatformAdministrators.LastAdministratorCode"/>).</returns>
    /// <exception cref="OrganizationUnavailableException">An active organization did not answer and the answer depends on
    /// it.</exception>
    public async Task<Result> CheckAsync(AdministratorsChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var result = Result.Success();
        await OrganizationScopes.RunAsServerAsync(_scopes, null, async services => result = await DecideAsync(services, change, cancellationToken));

        // The answer stands only while no other change could have been decided meanwhile.
        await _lock.EnsureHeldAsync(cancellationToken);
        return result;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => ReleaseAsync();

    /// <summary>
    /// Gives the lock back before the end of the scope that holds it, once the change is saved: what the request still does
    /// (its e-mails) keeps no other change waiting. The disposal then does nothing.
    /// </summary>
    /// <returns>A task.</returns>
    public async ValueTask ReleaseAsync()
    {
        if (_released)
        {
            return;
        }

        _released = true;
        try
        {
            await _lock.DisposeAsync();
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>
    /// Decides whether the change leaves an administrator.
    /// </summary>
    /// <param name="services">The services of the server's scope.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success or the refusal.</returns>
    private static async Task<Result> DecideAsync(IServiceProvider services, AdministratorsChange change, CancellationToken cancellationToken)
    {
        var master = services.GetRequiredService<MasterDbContext>();
        var across = services.GetRequiredService<IAcrossOrganizations>();
        var roles = await master.Roles.AsNoTracking()
            .Where(static r => r.Code == SystemRoles.Administrator
                || r.Permissions.Any(static p => p.ClaimType == PermissionClaimTypes.Permission && p.ClaimValue == Permissions.Administration.AllOrganizations))
            .Select(static r => new { r.Id, r.Code })
            .ToDictionaryAsync(static r => r.Id, static r => r.Code == SystemRoles.Administrator, cancellationToken);
        var organizations = await master.Organizations.AsNoTracking()
            .Where(static o => o.State == OrganizationState.Active)
            .OrderBy(static o => o.CreatedAt).ThenBy(static o => o.Id)
            .ToListAsync(cancellationToken);

        var takesSomeone = false;
        var silent = new List<Guid>();
        foreach (var organization in organizations)
        {
            var (done, staff) = await across.TryReadAsync(organization, db => ReadStaffAsync(db, [.. roles.Keys], cancellationToken), cancellationToken);
            if (!done || staff is null)
            {
                silent.Add(organization.Id);
                continue;
            }

            var before = staff.Where(p => Administers(p.Value, roles, strippedRole: null)).Select(static p => p.Key).ToHashSet();
            var after = HoldersAfter(organization.Id, staff, roles, change);
            var asked = before.Union(after).ToList();
            var able = (await master.Users.AsNoTracking()
                    .Where(u => asked.Contains(u.Id) && u.IsActive && u.PasswordHash != null)
                    .Select(static u => u.Id)
                    .ToListAsync(cancellationToken))
                .ToHashSet();
            if (after.Exists(id => able.Contains(id) && !change.Barred.Contains(id)))
            {
                return Result.Success();
            }

            takesSomeone |= before.Overlaps(able);
        }

        // Nobody stays in the organizations that answered. One that did not may hold the last administrator the change
        // takes away, or another one who stays: nothing is decided on a guess. A barred account that works in none of the
        // silent ones takes nobody away there, so an organization that is down keeps nobody from blocking an account.
        var barred = change.Barred.ToList();
        if (silent.Count > 0
            && (takesSomeone
                || change.SuspendedOrganization is not null
                || change.StrippedRole is not null
                || await master.Memberships.AnyAsync(m => silent.Contains(m.OrganizationId) && barred.Contains(m.UserId), cancellationToken)))
        {
            throw new OrganizationUnavailableException("An organization did not answer whether somebody still administers the platform after the change.");
        }

        return takesSomeone
            ? Error.Validation(
                Texts.T("Після цієї зміни ніхто не зможе керувати платформою. Спершу зробіть адміністратором усіх організацій іншу людину: з активованим і не заблокованим обліковим записом та посадою в активній організації."),
                PlatformAdministrators.LastAdministratorCode)
            : Result.Success();
    }

    /// <summary>
    /// The people who hold the permission in an organization after the change.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="staff">What its people hold now.</param>
    /// <param name="roles">The roles that grant the permission, and whether each is the administrator's own.</param>
    /// <param name="change">The change.</param>
    /// <returns>The people.</returns>
    private static List<Guid> HoldersAfter(Guid organization, Dictionary<Guid, Staff> staff, Dictionary<Guid, bool> roles, AdministratorsChange change)
    {
        if (organization == change.SuspendedOrganization)
        {
            return [];
        }

        var changed = organization == change.Organization ? change.People : new Dictionary<Guid, StaffAfterChange>();
        return
        [
            .. staff.Keys.Union(changed.Keys).Where(id =>
            {
                var now = staff.GetValueOrDefault(id) ?? new Staff([], Granted: false, Denied: false);
                return Administers(
                    changed.TryGetValue(id, out var then) ? new Staff([.. then.RoleIds], then.Granted ?? now.Granted, then.Denied ?? now.Denied) : now,
                    roles,
                    change.StrippedRole);
            }),
        ];
    }

    /// <summary>
    /// Whether somebody administers the platform by what they hold in an organization: the rule of
    /// <see cref="Shared.Access.PermissionResolver"/>, for a person who works there (without a position nothing is held).
    /// </summary>
    /// <param name="staff">What they hold.</param>
    /// <param name="roles">The roles that grant the permission, and whether each is the administrator's own.</param>
    /// <param name="strippedRole">The role that grants it no more, if any.</param>
    /// <returns>The result.</returns>
    private static bool Administers(Staff staff, Dictionary<Guid, bool> roles, Guid? strippedRole)
    {
        if (staff.RoleIds.Count == 0)
        {
            return false;
        }

        var granting = staff.RoleIds.Where(id => roles.ContainsKey(id) && id != strippedRole).ToList();
        return granting.Exists(id => roles[id]) || ((granting.Count > 0 || staff.Granted) && !staff.Denied);
    }

    /// <summary>
    /// Reads who may hold the permission in an organization: the positions with a role that grants it, the individual
    /// grants and denials, and the positions of the people with a grant (it counts only for someone who works there).
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="roleIds">The roles that grant the permission.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What each of them holds.</returns>
    private static async Task<Dictionary<Guid, Staff>> ReadStaffAsync(OrganizationDbContext db, List<Guid> roleIds, CancellationToken cancellationToken)
    {
        var overrides = await db.UserPermissionOverrides.AsNoTracking()
            .Where(static o => o.ClaimValue == Permissions.Administration.AllOrganizations)
            .Select(static o => new { o.UserId, o.ClaimType })
            .ToListAsync(cancellationToken);
        var granted = overrides.Where(static o => o.ClaimType == PermissionClaimTypes.Permission).Select(static o => o.UserId).ToHashSet();
        var denied = overrides.Where(static o => o.ClaimType == PermissionClaimTypes.DeniedPermission).Select(static o => o.UserId).ToHashSet();
        var named = granted.ToList();
        var positions = await db.StaffPositions.AsNoTracking()
            .Where(p => roleIds.Contains(p.RoleId) || named.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.RoleId })
            .ToListAsync(cancellationToken);
        var staff = positions
            .GroupBy(static p => p.UserId)
            .ToDictionary(static g => g.Key, g => new Staff([.. g.Select(static p => p.RoleId)], granted.Contains(g.Key), denied.Contains(g.Key)));

        // An adjustment without such a position gives nothing now, but it counts with the position a change brings.
        foreach (var id in granted.Union(denied).Where(id => !staff.ContainsKey(id)))
        {
            staff[id] = new Staff([], granted.Contains(id), denied.Contains(id));
        }

        return staff;
    }

    /// <summary>
    /// What a person holds in an organization, as far as the permission goes.
    /// </summary>
    /// <param name="RoleIds">The roles of their positions (at least those that grant the permission).</param>
    /// <param name="Granted">Whether it is granted individually.</param>
    /// <param name="Denied">Whether it is denied individually.</param>
    private sealed record Staff(IReadOnlyCollection<Guid> RoleIds, bool Granted, bool Denied);
}
