using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Provisioning.Persistence;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// Reads the account when it has a position in the scope. The flags of what the reader may do follow the rules of the
/// commands (<see cref="UserDirectory.LoadForManagementAsync"/>): the account's permissions in every organization it
/// works in must be the reader's too — those of a position here in that position's organization (review R2-C01) —, and an account that also works elsewhere is changed as a whole only by a platform
/// administrator (review R2-N05). The taxpayer number is shown only to the person and to whoever may change the
/// account as a whole (review R2-T04), and so is whether and when its owner bound it to the account (review R2-W03). A
/// platform administrator also sees the other accounts holding the same number and may read the signed statements
/// (review R2-V03); nobody else learns anything of other accounts here. The locks and the activation pause are shown to
/// the administrators (review R1-T05).
/// </summary>
/// <param name="db">The master database (the account).</param>
/// <param name="organization">The organization's database (individual permissions, units).</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="directory">The positions of people.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="permissions">Resolves effective permissions.</param>
/// <param name="users">The rules of user administration shared with the commands.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="guards">The sign-in locks of the addresses.</param>
/// <param name="context">The organization of the request.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetUserHandler(
    MasterDbContext db,
    OrganizationDbContext organization,
    Catalog catalog,
    PositionDirectory directory,
    ICurrentUser currentUser,
    IPermissionResolver permissions,
    UserDirectory users,
    IAccessScope accessScope,
    SignInGuardStore guards,
    OrganizationContext context,
    TimeProvider timeProvider) : IRequestHandler<GetUserQuery, Result<UserDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<UserDetailsDto>> HandleAsync(GetUserQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.Id;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        var positions = await directory.GetAllAsync(id, cancellationToken);
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.View, cancellationToken);
        if (user is null || !scope.Overlaps(positions.Select(static p => p.UnitId)))
        {
            return UserDirectory.NotFound();
        }

        var now = timeProvider.GetUtcNow();
        var effective = await permissions.GetEffectivePermissionsAsync(id, cancellationToken);
        var hierarchy = await UnitHierarchy.LoadAsync(organization, catalog, cancellationToken);
        var member = await organization.FirstOrDefaultSplitAsync(
            organization.Members.AsNoTracking().Include(static m => m.Positions).Include(static m => m.PermissionOverrides),
            m => m.Id == id,
            cancellationToken);
        var manageScope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        var securityScope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Security, cancellationToken);
        var units = positions.Select(static p => p.UnitId).ToList();

        // An erased account is changed by nobody (review R5-D03), so its card offers no change.
        var withinHierarchy = !user.IsAnonymized && (id == currentUser.Id || await HoldsEverythingOfAsync(id, cancellationToken));
        var manageable = withinHierarchy && (await users.GetAccountsHoldingMoreAsync([id], manageScope, cancellationToken)).Count == 0;
        var securable = withinHierarchy && (await users.GetAccountsHoldingMoreAsync([id], securityScope, cancellationToken)).Count == 0;
        var canEditAccount = manageable && manageScope.Covers(units) && await users.CanChangeWholeAccountAsync(id, manageScope, cancellationToken);
        var canManageSecurity = securable && securityScope.Covers(units) && await users.CanChangeWholeAccountAsync(id, securityScope, cancellationToken);
        var newDevicesLockedUntil = await guards.LockedUntilAsync(SignInGuardStore.AddressKey(user.NormalizedEmail), cancellationToken);
        var numberShown = id == currentUser.Id || canEditAccount;
        var platform = currentUser.Has(Permissions.Administration.AllOrganizations);
        var holders = platform && user.TaxNumber is { } number ? await GetOtherHoldersAsync(id, number, cancellationToken) : null;

        return new UserDetailsDto(
            user.Id,
            user.Email!,
            user.LastName,
            user.FirstName,
            user.MiddleName,
            user.FullName,
            user.PhoneNumber,
            numberShown ? user.TaxNumber : null,
            user.TaxNumber is not null,
            user.IsActive,
            user.TwoFactorEnabled,
            user.AwaitsActivation,
            user.LockoutEnd > now,
            user.CreatedAt,
            user.LastSignInAt,
            positions
                .Select(p =>
                {
                    var owner = hierarchy.OrganizationOf(p.UnitId);
                    return new UserPositionDto(
                        p.UnitId,
                        p.UnitName,
                        new UnitRefDto(owner, hierarchy.Names.GetValueOrDefault(owner, string.Empty)),
                        p.RoleId,
                        StoredText.Display(p.RoleName) ?? p.RoleName,
                        p.Title,
                        p.IsPrimary,
                        manageScope.Contains(p.UnitId));
                })
                .ToList(),
            member is null ? [] : [.. UserDirectory.Overrides(member, PermissionClaimTypes.Permission)],
            member is null ? [] : [.. UserDirectory.Overrides(member, PermissionClaimTypes.DeniedPermission)],
            [.. effective],
            CanEditAccount: canEditAccount,
            CanEditPositions: manageable && manageScope.Overlaps(units),
            CanManageSecurity: canManageSecurity,
            PhotoId: user.PhotoId,
            LockedOutUntil: user.LockoutEnd > now ? user.LockoutEnd : null,
            NewDevicesLockedUntil: newDevicesLockedUntil,
            ActivationPausedUntil: user.AwaitsActivation && user.ActivationPausedUntil > now ? user.ActivationPausedUntil : null,
            LongActivationCodes: user.AwaitsActivation && user.LongActivationCodes,
            SecondFactorFailures: user.AccessFailedCount,
            PasskeyCount: await db.Passkeys.CountAsync(p => p.UserId == user.Id, cancellationToken),
            EmailConfirmed: user.EmailConfirmed,
            TaxNumberConfirmed: numberShown && user.TaxNumber is not null ? user.TaxNumberConfirmedAt is not null : null,
            TaxNumberConfirmedAt: numberShown && user.TaxNumber is not null ? user.TaxNumberConfirmedAt : null,
            TaxNumberHolders: holders,
            CanReadTaxNumberEvidence: platform,
            ProvisionedBy: await GetProvisionedByAsync(id, cancellationToken),
            Revision: UserDirectory.RevisionOf(user, member, numberShown));
    }

    /// <summary>
    /// The connection of this organization that created the account; another organization's is not told of here.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The connection, or <see langword="null"/>.</returns>
    private Task<ProvisionedByDto?> GetProvisionedByAsync(Guid id, CancellationToken cancellationToken)
    {
        var here = context.Require().Id;
        return db.ProvisionedAccounts.AsNoTracking()
            .Where(a => a.UserId == id && a.OrganizationId == here)
            .Select(static a => new ProvisionedByDto(a.ConnectionName, a.CreatedAt, a.RemovedAt == null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The other accounts holding the taxpayer number (a platform administrator's card, review R2-V03), the confirmed one
    /// first, each with the code of its earliest organization.
    /// </summary>
    /// <param name="id">The account of the card.</param>
    /// <param name="taxNumber">Its number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The other holders.</returns>
    private async Task<IReadOnlyList<TaxNumberHolderDto>> GetOtherHoldersAsync(Guid id, string taxNumber, CancellationToken cancellationToken)
    {
        var holders = await db.Users.AsNoTracking()
            .Where(u => u.TaxNumber == taxNumber && u.Id != id)
            .OrderBy(static u => u.TaxNumberConfirmedAt == null)
            .ThenBy(static u => u.LastName)
            .ThenBy(static u => u.Id)
            .Select(static u => new { u.Id, u.Email, u.LastName, u.FirstName, u.MiddleName, u.TaxNumberConfirmedAt })
            .ToListAsync(cancellationToken);
        var ids = holders.Select(static h => h.Id).ToList();
        var memberships = await db.Memberships.AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Join(db.Organizations, static m => m.OrganizationId, static o => o.Id, static (m, o) => new { m.UserId, m.CreatedAt, o.Code })
            .OrderBy(static m => m.CreatedAt)
            .ToListAsync(cancellationToken);
        return
        [
            .. holders.Select(h => new TaxNumberHolderDto(
                h.Id,
                h.Email ?? string.Empty,
                h.LastName + " " + h.FirstName + (h.MiddleName is null ? string.Empty : " " + h.MiddleName),
                h.TaxNumberConfirmedAt,
                memberships.FirstOrDefault(m => m.UserId == h.Id)?.Code)),
        ];
    }

    /// <summary>
    /// Whether the reader holds every permission the account holds here and in every organization it works in (the
    /// check of the commands). An organization of the account that does not answer makes the commands refuse, so the
    /// page offers no change either.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the account is within the reader's powers.</returns>
    private async Task<bool> HoldsEverythingOfAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            return (await users.GetPermissionsEverywhereAsync(id, cancellationToken)).All(currentUser.Has);
        }
        catch (OrganizationUnavailableException)
        {
            return false;
        }
    }
}
