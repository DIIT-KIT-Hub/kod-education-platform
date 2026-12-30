using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Modules.People.Provisioning.Persistence;
using ODC.Modules.People.Provisioning.Services;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.PublicApi;

/// <summary>
/// Creates and changes accounts for a provisioning connection by the rules of user administration
/// (<see cref="UserDirectory"/>), held to what a connection may touch (<see cref="ProvisioningRules"/>). The entry of a change
/// waits for the save of the organization's database, so the organization's trail holds it.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="organization">The organization's database.</param>
/// <param name="context">The organization of the unit of work.</param>
/// <param name="rules">What a connection may touch.</param>
/// <param name="directory">The rules of user administration.</param>
/// <param name="scope">What the current administrator administers.</param>
/// <param name="identity">Saves the accounts.</param>
/// <param name="activation">The activation requests of an address.</param>
/// <param name="administrators">Keeps somebody who administers the platform.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class AccountProvisioning(
    MasterDbContext db,
    OrganizationDbContext organization,
    OrganizationContext context,
    ProvisioningRules rules,
    UserDirectory directory,
    IAccessScope scope,
    IIdentityService identity,
    IActivationRequests activation,
    PlatformAdministrators administrators,
    IAuditLogger audit,
    TimeProvider time) : IAccountProvisioning
{
    /// <inheritdoc />
    public async Task<Result> CheckTargetAsync(Guid unitId, Guid roleId, CancellationToken cancellationToken)
    {
        var administered = await scope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        if (!administered.Contains(unitId))
        {
            return Error.Forbidden(Texts.T(UserDirectory.OutsideScopeMessage));
        }

        if (await directory.ValidatePositionsAsync([new PositionInputDto(unitId, roleId, null, true)], cancellationToken) is { } refusal)
        {
            return refusal;
        }

        return await rules.CheckTargetAsync(unitId, roleId, cancellationToken) is null
            ? Result.Success()
            : Error.Validation(Texts.T("Цю роль з'єднання не може надавати: вона керує людьми або діє в усьому кабінеті."), ProvisioningCodes.Target);
    }

    /// <inheritdoc />
    public bool IsRoleAllowed(IEnumerable<string> permissions) => ProvisioningRules.IsAllowed(permissions);

    /// <inheritdoc />
    public async Task<ProvisionedPageDto> ListAsync(ProvisioningSourceDto source, ProvisionedFilterDto filter, int skip, int take, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var marks = Kept(source).AsNoTracking();
        if (filter.ExternalId is { } externalId)
        {
            marks = marks.Where(a => a.ExternalId == externalId);
        }

        if (filter.Email is { } email)
        {
            var normalized = email.ToUpperInvariant();
            var holders = db.Users.Where(u => u.NormalizedEmail == normalized).Select(static u => u.Id);
            marks = marks.Where(a => holders.Contains(a.UserId));
        }

        var total = await marks.CountAsync(cancellationToken);
        if (take <= 0 || skip >= total)
        {
            return new ProvisionedPageDto([], total);
        }

        var page = await marks.OrderBy(static a => a.CreatedAt).ThenBy(static a => a.UserId).Skip(skip).Take(take).ToListAsync(cancellationToken);
        var ids = page.ConvertAll(static a => a.UserId);
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(static u => u.Id, cancellationToken);
        return new ProvisionedPageDto(page.ConvertAll(a => Describe(users[a.UserId], a)), total);
    }

    /// <inheritdoc />
    public async Task<ProvisionedAccountDto?> FindAsync(ProvisioningSourceDto source, Guid id, CancellationToken cancellationToken)
    {
        var mark = await Kept(source).AsNoTracking().FirstOrDefaultAsync(a => a.UserId == id, cancellationToken);
        var user = mark is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        return mark is null || user is null ? null : Describe(user, mark);
    }

    /// <inheritdoc />
    public async Task<Result<ProvisionedAccountDto>> CreateAsync(ProvisioningSourceDto source, ProvisionedProfileDto profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(profile);
        if (await rules.CheckTargetAsync(source.UnitId, source.RoleId, cancellationToken) is { } target)
        {
            return target;
        }

        if (await rules.CheckAddressesAsync(source.ConnectionId, cancellationToken) is { } spent)
        {
            return spent;
        }

        var holder = await FindHolderAsync(profile.Email, cancellationToken);
        if (holder is null)
        {
            return await IsIdentifierTakenAsync(source, profile.ExternalId, null, cancellationToken)
                ? ProvisioningRules.Taken()
                : await RunAsync(() => AddAsync(source, profile, cancellationToken));
        }

        var mark = await db.ProvisionedAccounts.FirstOrDefaultAsync(a => a.UserId == holder.Id, cancellationToken);

        // An erased account is taken over by no connection (review R5-D03): its address answers like any other taken one.
        if (mark is null || holder.IsAnonymized || !await MayTakeOverAsync(source, mark, cancellationToken))
        {
            return await rules.RefuseAddressAsync(source, holder, cancellationToken);
        }

        if (await IsIdentifierTakenAsync(source, profile.ExternalId, holder.Id, cancellationToken))
        {
            return ProvisioningRules.Taken();
        }

        return await RunAsync(() => TakeOverAsync(source, holder, mark, profile, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<Result<ProvisionedAccountDto>> ChangeAsync(ProvisioningSourceDto source, Guid id, string? expectedVersion, ProvisionedProfileDto profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(profile);

        // Blocking is decided like an administrator's, one change of the platform's administrators at a time: an account given
        // that power meanwhile is out of reach before anything is saved.
        await using var hold = profile.IsActive ? null : await administrators.HoldAsync(cancellationToken);
        if (!profile.IsActive && hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        if (await LoadAsync(source, id, cancellationToken) is not ({ } user, { } mark))
        {
            return UserDirectory.NotFound();
        }

        var current = Describe(user, mark);
        if (expectedVersion is not null && expectedVersion != current.Version)
        {
            return Changed();
        }

        // The systems send everybody again and again: a person who is as they should be is no change.
        if (current.Profile == profile)
        {
            return current;
        }

        if (await rules.CheckReachAsync(mark, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (!string.Equals(user.Email, profile.Email, StringComparison.OrdinalIgnoreCase))
        {
            if (await rules.CheckAddressesAsync(source.ConnectionId, cancellationToken) is { } spent)
            {
                return spent;
            }

            if (await FindHolderAsync(profile.Email, cancellationToken) is { } holder)
            {
                return await rules.RefuseAddressAsync(source, holder, cancellationToken);
            }
        }

        if (await IsIdentifierTakenAsync(source, profile.ExternalId, id, cancellationToken))
        {
            return ProvisioningRules.Taken();
        }

        return await RunAsync(() => SaveProfileAsync(user, mark, current, profile, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<Result> RemoveAsync(ProvisioningSourceDto source, Guid id, string? expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var hold = await administrators.HoldAsync(cancellationToken);
        if (hold is null)
        {
            return PlatformAdministrators.Busy();
        }

        if (await LoadAsync(source, id, cancellationToken) is not ({ } user, { } mark))
        {
            return UserDirectory.NotFound();
        }

        if (expectedVersion is not null && expectedVersion != Describe(user, mark).Version)
        {
            return Changed();
        }

        if (await rules.CheckReachAsync(mark, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        var removed = await RunAsync<Guid>(async () =>
        {
            var saved = await identity.UpdateAndEndSessionsAsync(user, () =>
            {
                directory.DiscardNotices();
                audit.Discard();
                user.SetActive(false);
                audit.Add(AuditActions.ScimUserRemoved, nameof(User), id.ToString(), $"З'єднання «{mark.ConnectionName}»: заблоковано {user.Email}, посаду, яку надало з'єднання, знято", AuditTrail.Organization);
                return Task.FromResult(Result.Success());
            });
            if (!saved.IsSuccess)
            {
                return saved.Error;
            }

            // The mark goes last: a removal cut off before it is finished by the same request sent again.
            await PlaceAsync(user, (mark.OrganizationUnitId, mark.RoleId), null, cancellationToken);
            mark.Remove(time.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            return id;
        });
        return removed.IsSuccess ? Result.Success() : removed.Error;
    }

    /// <summary>
    /// What the connection may change of an account, as it is.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="externalId">The external identifier.</param>
    /// <returns>The profile.</returns>
    private static ProvisionedProfileDto ProfileOf(User user, string? externalId)
        => new(user.Email ?? string.Empty, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, externalId, user.IsActive);

    /// <summary>
    /// Describes an account to the connection.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="mark">Its mark.</param>
    /// <returns>The account with its version.</returns>
    private static ProvisionedAccountDto Describe(User user, ProvisionedAccount mark)
    {
        var profile = ProfileOf(user, mark.ExternalId);
        var updated = user.UpdatedAt is { } changed && changed > mark.UpdatedAt ? changed : mark.UpdatedAt;
        return new ProvisionedAccountDto(user.Id, profile, user.CreatedAt, updated, VersionOf(profile));
    }

    /// <summary>
    /// The version of a profile: a digest of its values, so it changes with them alone and never by a sign-in.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>128 bits as base64url.</returns>
    private static string VersionOf(ProvisionedProfileDto profile)
    {
        // No value holds U+001F: the texts of the cabinet are free of control characters where one could move a boundary.
        var text = string.Join('\u001f', profile.Email, profile.LastName, profile.FirstName, profile.MiddleName, profile.PhoneNumber, profile.ExternalId, profile.IsActive ? "1" : "0");
        return Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(text)).AsSpan(0, 16));
    }

    /// <summary>
    /// The refusal of a change made from another version.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Changed()
        => Error.Conflict(Texts.T("Обліковий запис змінився після того, як його прочитали. Прочитайте його ще раз."), ProvisioningCodes.VersionMismatch);

    /// <summary>
    /// The marks of the accounts a connection keeps here now. An erased account is none of them (review R5-D03): the
    /// connection neither reads it nor fills it in or unblocks it again, which the next restore of the platform from a
    /// backup of before the erasure would undo.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <returns>The query.</returns>
    private IQueryable<ProvisionedAccount> Kept(ProvisioningSourceDto source)
    {
        var (connection, here) = (source.ConnectionId, context.Require().Id);
        var erased = db.Users.Where(static u => u.Email!.EndsWith(User.AnonymizedDomain)).Select(static u => u.Id);
        return db.ProvisionedAccounts.Where(a => a.ConnectionId == connection && a.OrganizationId == here && a.RemovedAt == null && !erased.Contains(a.UserId));
    }

    /// <summary>
    /// Reads an account of the connection to change it.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="id">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account and its mark, or nothing.</returns>
    private async Task<(User? User, ProvisionedAccount? Mark)> LoadAsync(ProvisioningSourceDto source, Guid id, CancellationToken cancellationToken)
    {
        var mark = await Kept(source).AsTracking().FirstOrDefaultAsync(a => a.UserId == id, cancellationToken);
        return mark is null ? (null, null) : (await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken), mark);
    }

    /// <summary>
    /// Finds the account with an address.
    /// </summary>
    /// <param name="email">The address in the cabinet's form.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account, if any.</returns>
    private Task<User?> FindHolderAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.ToUpperInvariant();
        return db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
    }

    /// <summary>
    /// Whether another account of the connection has an external identifier.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="externalId">The identifier.</param>
    /// <param name="except">The account that may have it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> IsIdentifierTakenAsync(ProvisioningSourceDto source, string? externalId, Guid? except, CancellationToken cancellationToken)
    {
        var connection = source.ConnectionId;
        return externalId is not null
            && await db.ProvisionedAccounts.AnyAsync(a => a.ConnectionId == connection && a.ExternalId == externalId && a.UserId != except, cancellationToken);
    }

    /// <summary>
    /// Whether the connection may take over an account: a connection of this very organization created it, no connection keeps
    /// it now (it was let go, its connection was revoked, or a creation was cut off before the position), and it is within
    /// what a connection may touch, with the role it had and with the one it gets.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="mark">The mark of the account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> MayTakeOverAsync(ProvisioningSourceDto source, ProvisionedAccount mark, CancellationToken cancellationToken)
    {
        if (mark.OrganizationId != context.Require().Id)
        {
            return false;
        }

        var free = mark.RemovedAt is not null
            || source.Former.Contains(mark.ConnectionId)
            || (mark.ConnectionId == source.ConnectionId && !await organization.StaffPositions.AnyAsync(p => p.UserId == mark.UserId, cancellationToken));
        return free && await rules.CheckReachAsync(mark, cancellationToken) is null;
    }

    /// <summary>
    /// Creates the account with its invitation, then its position.
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="profile">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account as it is after the change.</returns>
    private async Task<Result<ProvisionedAccountDto>> AddAsync(ProvisioningSourceDto source, ProvisionedProfileDto profile, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var user = new User(profile.Email, profile.LastName, profile.FirstName, profile.MiddleName);
        user.UpdatePersonalData(profile.LastName, profile.FirstName, profile.MiddleName, profile.PhoneNumber);
        user.SetActive(profile.IsActive);
        var mark = new ProvisionedAccount(user.Id, context.Require().Id, now);
        mark.Keep(source.ConnectionId, source.ConnectionName, source.UnitId, source.RoleId, now);
        mark.Identify(profile.ExternalId, now);

        // The mark and the invitation go with the account in one save: no account of a connection is ever without the one,
        // and a creation cut off before the position leaves nobody without the other (review R10-E01).
        db.ProvisionedAccounts.Add(mark);
        audit.Add(AuditActions.ScimUserCreated, nameof(User), user.Id.ToString(), $"З'єднання «{source.ConnectionName}»: створено {user.Email} ({user.FullName})", AuditTrail.Organization);
        if (user.IsActive)
        {
            directory.QueueActivationCall(user);
        }

        var created = await identity.CreateAsync(user);
        if (!created.IsSuccess)
        {
            db.DiscardChanges();
            return await FindHolderAsync(profile.Email, cancellationToken) is null ? created.Error : ProvisioningRules.Taken();
        }

        await PlaceAsync(user, null, (source.UnitId, source.RoleId), cancellationToken);
        return Describe(user, mark);
    }

    /// <summary>
    /// Puts an account another connection of the organization created under this one, or finishes a creation of this one that
    /// was cut off before the position: the system got no answer then, so the person is invited again (review R10-E01).
    /// </summary>
    /// <param name="source">The connection.</param>
    /// <param name="user">The account.</param>
    /// <param name="mark">Its mark.</param>
    /// <param name="profile">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account as it is after the change.</returns>
    private async Task<Result<ProvisionedAccountDto>> TakeOverAsync(ProvisioningSourceDto source, User user, ProvisionedAccount mark, ProvisionedProfileDto profile, CancellationToken cancellationToken)
    {
        var before = Describe(user, mark);
        var former = (mark.OrganizationUnitId, mark.RoleId);
        var isFinishing = mark.RemovedAt is null && mark.ConnectionId == source.ConnectionId;
        var saved = await SaveAccountAsync(
            user,
            before,
            profile,
            () =>
            {
                var now = time.GetUtcNow();
                mark.Keep(source.ConnectionId, source.ConnectionName, source.UnitId, source.RoleId, now);
                mark.Identify(profile.ExternalId, now);

                // Whoever is unblocked by this very change is called already.
                if (isFinishing && before.Profile.IsActive && user.IsActive)
                {
                    directory.QueueActivationCall(user);
                }

                audit.Add(AuditActions.ScimUserCreated, nameof(User), user.Id.ToString(), $"З'єднання «{source.ConnectionName}»: повернуто {user.Email} ({user.FullName})", AuditTrail.Organization);
            },
            cancellationToken);
        if (!saved.IsSuccess)
        {
            return saved.Error;
        }

        await PlaceAsync(user, former, (source.UnitId, source.RoleId), cancellationToken);
        return Describe(user, mark);
    }

    /// <summary>
    /// Saves a changed profile with its entry.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="mark">Its mark.</param>
    /// <param name="before">The account as the change was decided on.</param>
    /// <param name="profile">The person as they should be.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The account as it is after the change.</returns>
    private async Task<Result<ProvisionedAccountDto>> SaveProfileAsync(User user, ProvisionedAccount mark, ProvisionedAccountDto before, ProvisionedProfileDto profile, CancellationToken cancellationToken)
    {
        var (action, what) = (before.Profile.IsActive, profile.IsActive) switch
        {
            (true, false) => (AuditActions.ScimUserBlocked, "заблоковано"),
            (false, true) => (AuditActions.ScimUserUnblocked, "розблоковано"),
            _ => (AuditActions.ScimUserUpdated, "змінено"),
        };
        var saved = await SaveAccountAsync(
            user,
            before,
            profile,
            () =>
            {
                mark.Identify(profile.ExternalId, time.GetUtcNow());
                audit.Add(action, nameof(User), user.Id.ToString(), $"З'єднання «{mark.ConnectionName}»: {what} {user.Email}", AuditTrail.Organization);
            },
            cancellationToken);
        if (!saved.IsSuccess)
        {
            return saved.Error;
        }

        // Nothing changes there but the copy of the profile, which has its own way: this save writes the entry.
        await organization.SaveChangesAsync(cancellationToken);
        return Describe(user, mark);
    }

    /// <summary>
    /// Saves the account by the rules of the user card: made again on the account read again after a lost race, never over a
    /// change somebody else made meanwhile.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="before">The account as the change was decided on.</param>
    /// <param name="profile">The person as they should be.</param>
    /// <param name="mark">Changes the mark and adds the entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private Task<Result> SaveAccountAsync(User user, ProvisionedAccountDto before, ProvisionedProfileDto profile, Action mark, CancellationToken cancellationToken)
    {
        return before.Profile.IsActive && !profile.IsActive ? identity.UpdateAndEndSessionsAsync(user, ApplyAsync) : identity.UpdateAsync(user, ApplyAsync);

        async Task<Result> ApplyAsync()
        {
            directory.DiscardNotices();
            audit.Discard();
            if (VersionOf(ProfileOf(user, before.Profile.ExternalId)) != before.Version)
            {
                return Changed();
            }

            if (!string.Equals(user.Email, profile.Email, StringComparison.OrdinalIgnoreCase))
            {
                // Like an administrator's change: the former address is told, the new one is unproven, and a code e-mailed to
                // the former one opens nothing.
                var (previous, confirmed) = (user.Email, user.EmailConfirmed);
                user.ChangeEmail(profile.Email);
                directory.QueueEmailChangedNotice(user, previous, confirmed);
                await activation.CloseForChangedEmailAsync(user, previous, cancellationToken);
            }

            user.UpdatePersonalData(profile.LastName, profile.FirstName, profile.MiddleName, profile.PhoneNumber);
            var unblocked = profile.IsActive && !user.IsActive;
            user.SetActive(profile.IsActive);
            if (unblocked)
            {
                directory.QueueActivationCall(user);
            }

            mark();
            return Result.Success();
        }
    }

    /// <summary>
    /// Takes away the position a connection gave and gives another; every other position stays as it is. The save writes the
    /// waiting entry, keeps the membership and announces a departure.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="former">The position taken away, if any.</param>
    /// <param name="given">The position given, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task PlaceAsync(User user, (Guid UnitId, Guid RoleId)? former, (Guid UnitId, Guid RoleId)? given, CancellationToken cancellationToken)
    {
        var member = await directory.GetMemberAsync(user, cancellationToken);
        List<(Guid UnitId, Guid RoleId, string? Title, bool IsPrimary)> positions =
        [
            .. member.Positions
                .Where(p => (p.OrganizationUnitId, p.RoleId) != former)
                .Select(static p => (p.OrganizationUnitId, p.RoleId, p.Title, p.IsPrimary)),
        ];
        if (given is { } position && !positions.Exists(p => (p.UnitId, p.RoleId) == position))
        {
            positions.Add((position.UnitId, position.RoleId, null, !positions.Exists(static p => p.IsPrimary)));
        }

        member.SetPositions(positions);
        await directory.SaveMembersAsync(cancellationToken);
    }

    /// <summary>
    /// Runs a change; a lost race over an address or an identifier is the one conflict every other is, and nothing of a
    /// change that failed waits for a later save.
    /// </summary>
    /// <typeparam name="T">What the change answers.</typeparam>
    /// <param name="change">The change.</param>
    /// <returns>The result.</returns>
    private async Task<Result<T>> RunAsync<T>(Func<Task<Result<T>>> change)
    {
        var result = await DomainErrors.RunGuardedAsync(change);
        if (result.IsSuccess)
        {
            return result;
        }

        directory.DiscardNotices();
        audit.Discard();
        db.DiscardChanges();
        return result.Error.Code == Error.Duplicate().Code ? ProvisioningRules.Taken() : result;
    }
}
