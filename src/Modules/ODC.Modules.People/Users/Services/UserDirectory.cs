using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Services;

/// <summary>
/// Rules shared by the user administration slices: administration is scoped to the organizations of the
/// administrator's positions (<see cref="AdministrationScope"/>), and nobody manages an account with more permissions
/// than their own (no privilege escalation).
/// </summary>
/// <param name="db">The master database (accounts, roles).</param>
/// <param name="organization">The organization's database (members, positions, units).</param>
/// <param name="catalog">The shared catalogs (which unit types are organizations).</param>
/// <param name="context">The organization of the request.</param>
/// <param name="memberships">The memberships of accounts (who works in which organization).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="permissions">Resolves effective permissions.</param>
/// <param name="accountPermissions">The permissions of an account in every organization it works in.</param>
/// <param name="accessScope">The administration scopes.</param>
/// <param name="guards">Counts the refused addresses of a person.</param>
/// <param name="limits">How many addresses of other organizations' accounts a person may be refused in a day.</param>
/// <param name="audit">Records the refused addresses.</param>
/// <param name="outbox">The e-mail outbox.</param>
/// <param name="emailOptions">The e-mail settings (site address for the links).</param>
/// <param name="domainEvents">The domain events of the request (a person who left the organization).</param>
/// <param name="timeProvider">The clock (when a person left the organization).</param>
/// <param name="identity">Ends the sign-ins of whoever lost a platform-wide permission.</param>
internal sealed class UserDirectory(
    MasterDbContext db,
    OrganizationDbContext organization,
    Catalog catalog,
    OrganizationContext context,
    Memberships memberships,
    ICurrentUser currentUser,
    IPermissionResolver permissions,
    IAccountPermissions accountPermissions,
    IAccessScope accessScope,
    SignInGuardStore guards,
    IOptions<RateLimitOptions> limits,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> emailOptions,
    DomainEvents domainEvents,
    TimeProvider timeProvider,
    IIdentityService identity)
{
    /// <summary>
    /// The error shown when a position is placed outside the organizations the current user manages.
    /// </summary>
    public const string OutsideScopeMessage = "Ви можете призначати посади лише в підрозділах організацій, якими керуєте.";

    /// <summary>
    /// The error shown when an account would be left without positions by an organization administrator.
    /// </summary>
    public const string NoPositionsMessage = "Призначте хоча б одну посаду в підрозділі своєї організації: обліковий запис без посад бачить лише адміністратор усіх організацій. Щоб припинити доступ, заблокуйте обліковий запис.";

    /// <summary>
    /// The error shown when an account also has positions in organizations the current user does not manage.
    /// </summary>
    public const string SharedAccountMessage = "Користувач також обіймає посади в організаціях, якими Ви не керуєте. Ви можете змінювати лише посади у своїх організаціях. Особисті дані, електронну пошту, статус і безпеку такого облікового запису змінює адміністратор усіх організацій.";

    /// <summary>
    /// The error shown when another account already has the taxpayer number.
    /// </summary>
    public const string TaxNumberTakenMessage = "Цей РНОКПП уже вказано в обліковому записі іншої людини: одна людина має один обліковий запис, і підпис її ключем належить лише йому.";

    /// <summary>
    /// The error code of a taxpayer number another account already has.
    /// </summary>
    public const string TaxNumberTakenCode = "tax_number_taken";

    /// <summary>
    /// The error shown to a platform administrator when another account already has the taxpayer number: it names that
    /// account by its e-mail (review R2-V03), since they see every account anyway.
    /// </summary>
    public const string TaxNumberTakenByMessage = "Цей РНОКПП уже вказано в обліковому записі {0}: одна людина має один обліковий запис, і підпис її ключем належить лише йому.";

    /// <summary>
    /// The error shown when an account the administrator may not see holds the typed address (audit finding TEN-05).
    /// </summary>
    public const string AddressUnavailableMessage = "Цю адресу не можна використати. Якщо вона належить людині, яку Ви додаєте, зверніться до адміністратора платформи.";

    /// <summary>
    /// The error code of an address that cannot be used.
    /// </summary>
    public const string AddressUnavailableCode = "address_unavailable";

    /// <summary>
    /// The error code of a person who used up the refused addresses of a day.
    /// </summary>
    public const string TooManyAddressesCode = "too_many_addresses";

    /// <summary>
    /// The error code of a change of one's own account that goes through the profile.
    /// </summary>
    public const string OwnAccountCode = "own_account";

    /// <summary>
    /// Gets a value indicating whether e-mails can be sent.
    /// </summary>
    public bool CanSendEmail => outbox.IsEnabled;

    /// <summary>
    /// The error of an account outside the scope or missing.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Користувача не знайдено."));

    /// <summary>
    /// Detects the spreadsheet format by the file extension.
    /// </summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The format or <see langword="null"/>.</returns>
    public static SpreadsheetFormat? DetectFormat(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".xlsx" => SpreadsheetFormat.Xlsx,
        ".csv" => SpreadsheetFormat.Csv,
        _ => null,
    };

    /// <summary>
    /// Wraps spreadsheet bytes into a downloadable file.
    /// </summary>
    /// <param name="content">The bytes.</param>
    /// <param name="baseName">The file name without extension.</param>
    /// <param name="format">The format.</param>
    /// <returns>The file.</returns>
    public static DownloadableFile ToFile(byte[] content, string baseName, SpreadsheetFormat format) => format == SpreadsheetFormat.Csv
        ? new DownloadableFile(new MemoryStream(content), $"{baseName}.csv", "text/csv")
        : new DownloadableFile(new MemoryStream(content), $"{baseName}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");

    /// <summary>
    /// Restricts a query to the people with at least one position in the scope.
    /// </summary>
    /// <param name="members">The query.</param>
    /// <param name="scope">The administration scope.</param>
    /// <returns>The restricted query.</returns>
    public static IQueryable<Member> InScope(IQueryable<Member> members, AdministrationScope scope)
    {
        if (scope.Units is not { } scoped)
        {
            return members;
        }

        var units = scoped.ToList();
        return members.Where(u => u.Positions.Any(p => units.Contains(p.OrganizationUnitId)));
    }

    /// <summary>
    /// Returns the units of a scope as a list usable in queries (empty for the cabinet-wide scope).
    /// </summary>
    /// <param name="scope">The administration scope.</param>
    /// <returns>The units.</returns>
    public static List<Guid> ScopeUnits(AdministrationScope scope) => scope.Units is { } units ? [.. units] : [];

    /// <summary>
    /// Gets the individually granted or denied permissions of a loaded member.
    /// </summary>
    /// <param name="member">The member with permission overrides.</param>
    /// <param name="claimType">The override claim type (<see cref="PermissionClaimTypes"/>).</param>
    /// <returns>The permission codes.</returns>
    public static HashSet<string> Overrides(Member member, string claimType)
        => member.PermissionOverrides.Where(o => o.ClaimType == claimType).Select(static o => o.ClaimValue).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// The refusal of a taxpayer number another account holds: a platform administrator (a cabinet-wide scope) is told
    /// which account (review R2-V03), anyone else only that another person's account holds it — they are refused only
    /// for accounts they may see (<see cref="FindVisibleTaxNumberHoldersAsync"/>), so they learn nothing new either way.
    /// </summary>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="holderEmail">The e-mail of the account that holds the number.</param>
    /// <returns>The error.</returns>
    public static Error TaxNumberTaken(AdministrationScope scope, string holderEmail)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.IsCabinetWide
            ? Error.Conflict(Texts.T(TaxNumberTakenByMessage, holderEmail), TaxNumberTakenCode)
            : Error.Conflict(Texts.T(TaxNumberTakenMessage), TaxNumberTakenCode);
    }

    /// <summary>
    /// The refusal of any new address once the day's refusals are used up.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TooManyForeignAddresses()
        => new(TooManyAddressesCode, Texts.T("За останню добу забагато адрес не вдалося використати. Спробуйте завтра або зверніться до адміністратора платформи."), ErrorType.TooManyRequests);

    /// <summary>
    /// Leaves out the copies of people who work elsewhere and hold no position here: a platform administrator at work
    /// here, a signer or chat member from another organization. An account without any position anywhere (just created,
    /// waiting for one) stays.
    /// </summary>
    /// <param name="users">The members of this organization.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The people of this organization.</returns>
    public async Task<IQueryable<Member>> GetPeopleOfThisOrganizationAsync(IQueryable<Member> users, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        var positionless = await users.Where(static u => !u.Positions.Any()).Select(static u => u.Id).ToListAsync(cancellationToken);
        if (positionless.Count == 0)
        {
            return users;
        }

        var elsewhere = await db.Memberships.AsNoTracking().Where(m => positionless.Contains(m.UserId)).Select(static m => m.UserId)
            .Union(db.Participations.AsNoTracking().Where(p => positionless.Contains(p.UserId)).Select(static p => p.UserId))
            .ToListAsync(cancellationToken);
        return elsewhere.Count == 0 ? users : users.Where(u => !elsewhere.Contains(u.Id));
    }

    /// <summary>
    /// Applies the grid filters.
    /// </summary>
    /// <param name="users">The query.</param>
    /// <param name="filter">The filters.</param>
    /// <param name="taxNumber">The taxpayer number the accounts hold, or <see langword="null"/> (checked first: <see cref="CheckTaxNumberFilter"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The filtered query.</returns>
    public async Task<IQueryable<Member>> FilterAsync(IQueryable<Member> users, UserFilterDto filter, string? taxNumber, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        users = await GetPeopleOfThisOrganizationAsync(users, cancellationToken);

        // The taxpayer numbers live with the accounts in the master database.
        if (TaxNumber.Normalize(taxNumber) is { } number)
        {
            var holders = await db.Users.AsNoTracking().Where(u => u.TaxNumber == number).Select(static u => u.Id).ToListAsync(cancellationToken);
            users = users.Where(u => holders.Contains(u.Id));
        }

        users = filter.Status switch
        {
            UserStatusFilter.Active => users.Where(static u => u.IsActive),
            UserStatusFilter.Blocked => users.Where(static u => !u.IsActive),
            UserStatusFilter.AwaitingActivation => users.Where(static u => u.IsActive && u.AwaitsActivation),
            _ => users,
        };

        if (filter.UnitId is { } unitId)
        {
            var hierarchy = await UnitHierarchy.LoadAsync(organization, catalog, cancellationToken);
            var subtree = hierarchy.WithDescendants([unitId]).ToList();
            users = users.Where(u => u.Positions.Any(p => subtree.Contains(p.OrganizationUnitId)));
        }

        if (filter.RoleId is { } roleId)
        {
            users = users.Where(u => u.Positions.Any(p => p.RoleId == roleId));
        }

        if (filter.Search is { } search)
        {
            var term = search;
            var address = EmailAddress.SearchTerm(term);
            users = users.Where(u =>
                u.LastName.Contains(term)
                || u.FirstName.Contains(term)
                || (u.MiddleName != null && u.MiddleName.Contains(term))
                || u.Email.Contains(address));
        }

        return users;
    }

    /// <summary>
    /// Checks the taxpayer number filter before <see cref="FilterAsync"/>: it is a platform administrator's (review
    /// R2-V03: <c>administration.all</c>) — they resolve who holds a number, while an organization's administrator would
    /// learn which of their people hold a number they may not see — and must be a valid number: a search by an empty one is
    /// refused, never answered with everyone.
    /// </summary>
    /// <param name="taxNumber">The number, or <see langword="null"/> for no such filter.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public Error? CheckTaxNumberFilter(string? taxNumber)
    {
        if (taxNumber is null)
        {
            return null;
        }

        if (!currentUser.Has(Permissions.Administration.AllOrganizations))
        {
            return Error.Forbidden(Texts.T("Фільтр за РНОКПП доступний лише адміністратору всіх організацій."));
        }

        try
        {
            return TaxNumber.Normalize(taxNumber) is null ? Error.Validation(Texts.T("РНОКПП має складатися з 10 цифр.")) : null;
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
    }

    /// <summary>
    /// Determines whether the current user may assign the role in a unit (prevents privilege escalation): they hold every
    /// permission of it there, by a position in that unit's organization — what they hold in another nested organization
    /// of the same database hands out nothing here (audit finding TEN-07). A role that carries a
    /// platform-wide permission (the support desk, the roles catalog) reaches beyond the organization, so only a holder
    /// of <c>roles.manage</c> hands it out.
    /// </summary>
    /// <param name="role">The role with its permissions.</param>
    /// <param name="unitId">The unit of the position.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanAssignAsync(Role role, Guid unitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (currentUser.Has(Permissions.Roles.Manage))
        {
            return true;
        }

        if (role.IsAdministrator || role.Permissions.Any(static p => OrganizationPermissions.PlatformWide.Contains(p.ClaimValue!)))
        {
            return false;
        }

        foreach (var permission in role.Permissions)
        {
            if (!(await accessScope.GetAdministrationScopeAsync(permission.ClaimValue!, cancellationToken)).Contains(unitId))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Validates positions: units and roles exist and the roles may be assigned there by the current user.
    /// </summary>
    /// <param name="positions">The positions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public async Task<Error?> ValidatePositionsAsync(IReadOnlyList<PositionInputDto> positions, CancellationToken cancellationToken)
    {
        var unitIds = positions.Select(static p => p.UnitId).Distinct().ToList();
        var roleIds = positions.Select(static p => p.RoleId).Distinct().ToList();

        if (await organization.OrganizationUnits.CountAsync(u => unitIds.Contains(u.Id), cancellationToken) != unitIds.Count)
        {
            return Error.Validation(Texts.T("Обраний підрозділ не знайдено."));
        }

        var roles = await db.Roles.AsNoTracking().Include(static r => r.Permissions).Where(r => roleIds.Contains(r.Id)).ToDictionaryAsync(static r => r.Id, cancellationToken);
        if (roles.Count != roleIds.Count)
        {
            return Error.Validation(Texts.T("Обрану роль не знайдено."));
        }

        foreach (var position in positions)
        {
            var role = roles[position.RoleId];
            if (!await CanAssignAsync(role, position.UnitId, cancellationToken))
            {
                return Error.Forbidden(Texts.T("Ви не можете призначати роль «{0}», оскільки вона надає більше прав, ніж маєте Ви.", Texts.T(role.Name)));
            }
        }

        return null;
    }

    /// <summary>
    /// Validates a taxpayer number typed for an account: ten digits with the right check digit, and no other account's
    /// among those whose number the administrator may see (<see cref="FindVisibleTaxNumberHoldersAsync"/>). An empty
    /// one is valid. A number another organization's account holds is not refused: refusing it would tell which numbers
    /// (and so which dates of birth) the platform knows (review R2-Q01); a certificate still ties a signature to one
    /// account only, the one whose owner signs the cabinet's statement of the number with it (<see cref="User.ConfirmedTaxNumberIndex"/>;
    /// review R2-W03: no document signature binds it). A platform administrator sees every account, so the refusal names
    /// the account that holds the number (review R2-V03); anyone else is told only that another person's account does.
    /// </summary>
    /// <param name="taxNumber">The number as typed.</param>
    /// <param name="accountId">The account it is for, or <see langword="null"/> for a new one.</param>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public async Task<Error?> ValidateTaxNumberAsync(string? taxNumber, Guid? accountId, AdministrationScope scope, CancellationToken cancellationToken)
    {
        string? normalized;
        try
        {
            normalized = TaxNumber.Normalize(taxNumber);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        if (normalized is null)
        {
            return null;
        }

        var holders = await FindVisibleTaxNumberHoldersAsync([normalized], scope, cancellationToken);
        var other = holders.Where(h => h.Id != accountId).Select(static h => h.Email).FirstOrDefault();
        return other is null ? null : TaxNumberTaken(scope, other);
    }

    /// <summary>
    /// Validates the taxpayer number typed for an existing account only when it changes (review R2-V03): the number the
    /// account already holds — even one another account holds too, entered before — never blocks an edit of its name,
    /// phone or positions. A changed number goes through <see cref="ValidateTaxNumberAsync"/>.
    /// </summary>
    /// <param name="taxNumber">The number as typed (empty removes it).</param>
    /// <param name="account">The account.</param>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public Task<Error?> ValidateTaxNumberChangeAsync(string? taxNumber, User account, AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(account);
        return Same(account.TaxNumber, taxNumber)
            ? Task.FromResult<Error?>(null)
            : ValidateTaxNumberAsync(taxNumber, account.Id, scope, cancellationToken);
    }

    /// <summary>
    /// The accounts holding some taxpayer numbers whose number the administrator may see: every account for a
    /// cabinet-wide scope (a platform administrator resolves conflicts), else those they may change as a whole — every
    /// position here in the scope, no position in another organization —, as the user card shows the number
    /// (<c>GetUser</c>). The accounts of other organizations are never revealed (review R2-Q01): the same reads run
    /// whether any account holds a number or not.
    /// </summary>
    /// <param name="numbers">The normalized numbers.</param>
    /// <param name="scope">The administration scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The holders the administrator may see: the account, its e-mail and the number.</returns>
    public async Task<IReadOnlyList<(Guid Id, string Email, string TaxNumber)>> FindVisibleTaxNumberHoldersAsync(IReadOnlyCollection<string> numbers, AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        ArgumentNullException.ThrowIfNull(scope);
        var wanted = numbers.ToList();
        var holders = await db.Users.AsNoTracking()
            .Where(u => u.TaxNumber != null && wanted.Contains(u.TaxNumber))
            .Select(static u => new { u.Id, u.Email, u.TaxNumber })
            .ToListAsync(cancellationToken);
        var visible = await GetAccountsWithVisibleTaxNumberAsync([.. holders.Select(static h => h.Id)], scope, cancellationToken);
        return [.. holders.Where(h => visible.Contains(h.Id)).Select(static h => (h.Id, h.Email!, h.TaxNumber!))];
    }

    /// <summary>
    /// The accounts among the given ones whose taxpayer number the administrator may see, as the user card shows it
    /// (<c>GetUser</c>): every account for a cabinet-wide scope, else those they may change as a whole — every position
    /// here in the scope, no position in another organization, no permission here the administrator lacks (their own
    /// account included). Only the numbers of these accounts may decide an answer about a number (reviews R2-Q01,
    /// R2-V02, R2-W01): whatever any other account holds tells nothing. The same reads run whichever accounts are given.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="scope">The administration scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accounts whose number the administrator may see.</returns>
    public async Task<IReadOnlySet<Guid>> GetAccountsWithVisibleTaxNumberAsync(IReadOnlyCollection<Guid> ids, AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(scope);
        var wanted = ids.Distinct().ToList();
        if (scope.IsCabinetWide)
        {
            return wanted.ToHashSet();
        }

        var units = await GetPositionUnitsAsync(wanted, cancellationToken);
        var here = context.Require().Id;
        var elsewhere = await db.Memberships.AsNoTracking()
            .Where(m => wanted.Contains(m.UserId) && m.OrganizationId != here)
            .Select(static m => m.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var whole = wanted.Where(id => units.TryGetValue(id, out var placed) && scope.Covers(placed) && !elsewhere.Contains(id)).ToList();

        // The hierarchy rule of the card: the number of an account holding more than the administrator stays unseen.
        var held = await GetPermissionsHereAsync(whole, cancellationToken);
        return whole
            .Where(id => id == currentUser.Id || !held.TryGetValue(id, out var theirs) || theirs.All(currentUser.Has))
            .ToHashSet();
    }

    /// <summary>
    /// Determines whether the command keeps everything of the account except its positions: e-mail, personal data and,
    /// for owners of <c>roles.manage</c>, the individual permissions. A missing taxpayer number keeps the stored one: the
    /// account's page does not show it to whoever may change only the positions (review R2-T04). A number given for an
    /// account whose number the editor may not see is a change whatever it is (review R2-V02): compared with the stored
    /// one, the answer told whether a guess was right — the positions saved for the right number, a refusal for any other.
    /// </summary>
    /// <param name="user">The stored account.</param>
    /// <param name="member">The account's member with the individual permissions.</param>
    /// <param name="email">The normalized requested e-mail.</param>
    /// <param name="command">The command.</param>
    /// <param name="taxNumberVisible">Whether the editor may see the account's taxpayer number (their own account).</param>
    /// <returns><see langword="true"/> when only the positions may change.</returns>
    public bool IsAccountUnchanged(User user, Member member, string email, UserFormDto command, bool taxNumberVisible)
        => string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)
            && Same(user.LastName, command.LastName)
            && Same(user.FirstName, command.FirstName)
            && Same(user.MiddleName, command.MiddleName)
            && Same(user.PhoneNumber, command.PhoneNumber)
            && (command.TaxNumber is null || (taxNumberVisible && Same(user.TaxNumber, command.TaxNumber)))
            && (!currentUser.Has(Permissions.Roles.Manage)
                || (Overrides(member, PermissionClaimTypes.Permission).SetEquals(command.GrantedPermissions)
                    && Overrides(member, PermissionClaimTypes.DeniedPermission).SetEquals(command.DeniedPermissions)));

    /// <summary>
    /// Loads a user for a credential operation (<c>users.security</c>).
    /// </summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked user.</returns>
    public async Task<Result<User>> LoadForSecurityAsync(Guid id, CancellationToken cancellationToken)
    {
        var scope = await accessScope.GetAdministrationScopeAsync(Permissions.Users.Security, cancellationToken);
        return await LoadForManagementAsync(id, scope, requireWholeAccount: true, cancellationToken);
    }

    /// <summary>
    /// Loads somebody else's account for a reset of the password or the authenticator (<c>users.security</c>). One's own go
    /// through the profile, which asks for the current ones: a stolen session of an administrator must not clear the way to
    /// their account for good (audit AUTH-01).
    /// </summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked user.</returns>
    public async Task<Result<User>> LoadForResetAsync(Guid id, CancellationToken cancellationToken)
        => id == currentUser.Id
            ? Error.Validation(Texts.T("Власні пароль та автентифікатор змінюйте в профілі: там потрібно підтвердити, що це Ви."), OwnAccountCode)
            : await LoadForSecurityAsync(id, cancellationToken);

    /// <summary>
    /// Whether the account belongs to this organization alone, so that its administrator may change it as a whole
    /// (personal data, e-mail, status, password, second factor). The positions of other organizations live in their
    /// own databases, so the master's memberships decide: a person who also holds a position elsewhere (a platform
    /// administrator included: their administrator position is a membership) is changed as a whole only by a platform
    /// administrator (a cabinet-wide scope). Participations as a guest give the other organization no say over the
    /// account, so they do not count.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="scope">The administration scope of the operation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the account may be changed as a whole here.</returns>
    public async Task<bool> CanChangeWholeAccountAsync(Guid id, AdministrationScope scope, CancellationToken cancellationToken)
        => (await GetAccountsElsewhereAsync([id], scope, cancellationToken)).Count == 0;

    /// <summary>
    /// The permissions several accounts hold in this organization (one read for all of them).
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions of each account.</returns>
    public Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetPermissionsHereAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
        => permissions.GetEffectivePermissionsAsync(ids, cancellationToken);

    /// <summary>
    /// The account's permissions here and in every organization it works in: nobody manages a person who holds more
    /// anywhere (an administrator of another organization or of the platform) than the administrator holds here.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions.</returns>
    public async Task<HashSet<string>> GetPermissionsEverywhereAsync(Guid id, CancellationToken cancellationToken)
    {
        var target = new HashSet<string>(await permissions.GetEffectivePermissionsAsync(id, cancellationToken), StringComparer.Ordinal);
        target.UnionWith(await accountPermissions.GetCompleteUnionAsync(id, cancellationToken));
        return target;
    }

    /// <summary>
    /// The permissions of several accounts here and in every organization they work in (<see cref="GetPermissionsEverywhereAsync(Guid, CancellationToken)"/>)
    /// in one pass: one read here for all of them and one per organization of theirs (review R2-Q06).
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The permissions of each account.</returns>
    public async Task<Dictionary<Guid, HashSet<string>>> GetPermissionsEverywhereAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var here = await permissions.GetEffectivePermissionsAsync(ids, cancellationToken);
        var elsewhere = await accountPermissions.GetCompleteUnionsAsync(ids, cancellationToken);
        var result = new Dictionary<Guid, HashSet<string>>();
        foreach (var id in ids.Distinct())
        {
            var held = new HashSet<string>(StringComparer.Ordinal);
            if (here.TryGetValue(id, out var local))
            {
                held.UnionWith(local);
            }

            if (elsewhere.TryGetValue(id, out var union))
            {
                held.UnionWith(union);
            }

            result[id] = held;
        }

        return result;
    }

    /// <summary>
    /// Checks that a typed address is free for an account (audit finding TEN-05). The addresses of accounts are unique in
    /// the whole cabinet, so a taken one has to be refused in the end; what the refusal says depends on what the
    /// administrator may see anyway: a platform administrator, and whoever has the person among the people of their
    /// organizations, is told that the user exists; for any other account — of another organization, or without a position
    /// anywhere — the answer only says that the address cannot be used, is recorded in the platform's trail and counts
    /// against the person's daily limit (<see cref="RefuseForeignAddressesAsync"/>). Call it last, once the rest of the
    /// form is valid: a form refused for another reason tells nothing about its address.
    /// </summary>
    /// <param name="email">The normalized address.</param>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="operation">What is being done, for the audit entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAddressIsFreeAsync(string email, AdministrationScope scope, string operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(scope);
        if (await CheckAddressLimitAsync(scope, cancellationToken) is { } spent)
        {
            return spent;
        }

        var normalized = email.ToUpperInvariant();
        var holder = await db.Users.AsNoTracking().Where(u => u.NormalizedEmail == normalized).Select(static u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        if (holder is not { } id)
        {
            return null;
        }

        return scope.IsCabinetWide || scope.Overlaps((await GetPositionUnitsAsync([id], cancellationToken)).GetValueOrDefault(id) ?? [])
            ? Error.Conflict(Texts.T("Користувач із такою електронною поштою вже існує."))
            : await RefuseForeignAddressesAsync(1, operation, cancellationToken) ?? Error.Conflict(Texts.T(AddressUnavailableMessage), AddressUnavailableCode);
    }

    /// <summary>
    /// Refuses further addresses to a person who used up the day's refusals (<see cref="RefuseForeignAddressesAsync"/>):
    /// asked before an address is looked up, so a free and a taken one answer alike. A platform administrator sees every
    /// account and is not limited.
    /// </summary>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal or <see langword="null"/>.</returns>
    public async Task<Error?> CheckAddressLimitAsync(AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return !scope.IsCabinetWide && currentUser.Id is { } me && await guards.LockedUntilAsync(SignInGuardStore.ForeignAddressesKey(me), cancellationToken) is not null
            ? TooManyForeignAddresses()
            : null;
    }

    /// <summary>
    /// Counts addresses refused because an account the person may not see holds them, and records the refusal in the
    /// platform's trail (who, in which organization, how many; never the addresses: the trail is no list of whose they
    /// are). At most <see cref="RateLimitOptions.ForeignAddresses"/> a day are answered; past it nothing more is told until
    /// a day later. A trial import counts like a real one.
    /// </summary>
    /// <param name="count">The addresses refused.</param>
    /// <param name="operation">What was being done.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal to answer at all when they pass the day's limit, else <see langword="null"/>.</returns>
    public async Task<Error?> RefuseForeignAddressesAsync(int count, string operation, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return TooManyForeignAddresses();
        }

        // The guard locks at its threshold: the one past the limit locks it and is not answered any more.
        var day = TimeSpan.FromDays(1);
        var limit = new SignInGuardLimits(limits.Value.ForeignAddresses + 1, day, day);
        var passed = false;
        for (var counted = 0; counted < count && !passed; counted++)
        {
            var reservation = await guards.ReserveAsync(SignInGuardStore.ForeignAddressesKey(me), limit, cancellationToken);
            passed = !reservation.Allowed || reservation.Locks;
        }

        await audit.WriteAsync(
            AuditActions.UserAddressesRefused,
            me,
            currentUser.DisplayName,
            $"{operation} в організації {context.Require().Code}: адрес, що належать обліковим записам поза організаціями адміністратора, — {count}{(passed ? "; денний ліміт вичерпано" : string.Empty)}",
            cancellationToken);
        return passed ? TooManyForeignAddresses() : null;
    }

    /// <summary>
    /// The accounts among the given ones that also hold positions in another organization (none for a cabinet-wide
    /// scope, which manages every organization).
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="scope">The administration scope of the operation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accounts that belong to other organizations too.</returns>
    public async Task<IReadOnlySet<Guid>> GetAccountsElsewhereAsync(IReadOnlyCollection<Guid> ids, AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(scope);
        return scope.IsCabinetWide ? new HashSet<Guid>() : await GetAccountsWorkingElsewhereAsync(ids, cancellationToken);
    }

    /// <summary>
    /// The accounts among the given ones that also hold positions in another organization, whatever the scope (their
    /// permissions there count for the hierarchy rule).
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The accounts that work in other organizations too.</returns>
    public async Task<IReadOnlySet<Guid>> GetAccountsWorkingElsewhereAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var here = context.Require().Id;
        var elsewhere = await db.Memberships.AsNoTracking()
            .Where(m => ids.Contains(m.UserId) && m.OrganizationId != here)
            .Select(static m => m.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);
        return elsewhere.ToHashSet();
    }

    /// <summary>
    /// Loads a user for modification: the account must have a position in the administrator's organizations (all of
    /// its positions when <paramref name="requireWholeAccount"/> is set), and the current user's permissions must cover
    /// the target's permissions.
    /// </summary>
    /// <param name="id">The user identifier.</param>
    /// <param name="scope">The administration scope of the operation's permission.</param>
    /// <param name="requireWholeAccount">Whether the operation changes the account as a whole rather than only positions.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked user.</returns>
    public async Task<Result<User>> LoadForManagementAsync(Guid id, AdministrationScope scope, bool requireWholeAccount, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        var units = await organization.StaffPositions.Where(p => p.UserId == id).Select(static p => p.OrganizationUnitId).ToListAsync(cancellationToken);
        if (user is null || !scope.Overlaps(units))
        {
            return NotFound();
        }

        if (requireWholeAccount && (!scope.Covers(units) || !await CanChangeWholeAccountAsync(id, scope, cancellationToken)))
        {
            return Error.Forbidden(Texts.T(SharedAccountMessage));
        }

        if (id != currentUser.Id)
        {
            var target = await GetPermissionsEverywhereAsync(id, cancellationToken);
            if (target.Any(p => !currentUser.Has(p)))
            {
                return Error.Forbidden(Texts.T("Цей обліковий запис має більше прав, ніж Ви, тому Ви не можете ним керувати."));
            }
        }

        return user;
    }

    /// <summary>
    /// Loads the tracked member of an account with its positions and individual permissions, creating it from the account
    /// when the organization does not know the person yet.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked member.</returns>
    public async Task<Member> GetMemberAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var member = await organization.FirstOrDefaultSplitAsync(organization.Members.Include(static m => m.Positions).Include(static m => m.PermissionOverrides), m => m.Id == user.Id, cancellationToken);
        if (member is null)
        {
            member = new Member(MemberProfile.Of(user));
            organization.Members.Add(member);
        }

        return member;
    }

    /// <summary>
    /// The units of the positions of each account.
    /// </summary>
    /// <param name="userIds">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The units by account (accounts without positions are left out).</returns>
    public async Task<Dictionary<Guid, List<Guid>>> GetPositionUnitsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var positions = await organization.StaffPositions
            .Where(p => userIds.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.OrganizationUnitId })
            .ToListAsync(cancellationToken);
        return positions.GroupBy(static p => p.UserId).ToDictionary(static g => g.Key, static g => g.Select(static p => p.OrganizationUnitId).ToList());
    }

    /// <summary>
    /// Saves the changed positions and individual permissions (the organization's database) and records who works in the
    /// organization now (the memberships of the master database). A person whose last position there is gone left the
    /// organization: what they took part in as a member lets them go (<see cref="LeftOrganization"/>). The sign-ins of a
    /// person who lost a platform-wide permission end, like those of the holders of a role that lost one.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task SaveMembersAsync(CancellationToken cancellationToken)
    {
        var people = organization.ChangeTracker.Entries<Member>().Select(static e => e.Entity.Id).Distinct().ToList();
        var before = await permissions.GetEffectivePermissionsAsync(people, cancellationToken);
        await organization.SaveChangesAsync(cancellationToken);
        var placed = await organization.StaffPositions.Where(p => people.Contains(p.UserId)).Select(static p => p.UserId).Distinct().ToListAsync(cancellationToken);
        var here = context.Require().Id;

        // The members who lost their last position are announced in the organization's outbox before their membership
        // ends (review R4-N04): a crash in between leaves a membership the next start ends and announces again (the
        // reactions bear a second delivery), never an ended membership nobody announced.
        var leaving = await memberships.GetMembersAmongAsync(here, [.. people.Where(id => !placed.Contains(id))], cancellationToken);
        if (leaving.Count > 0)
        {
            var now = timeProvider.GetUtcNow();
            foreach (var member in organization.ChangeTracker.Entries<Member>().Select(static e => e.Entity).Where(m => leaving.Contains(m.Id)))
            {
                member.Leave(now);
            }

            foreach (var left in leaving)
            {
                domainEvents.Raise(new LeftOrganization(left));
            }

            await organization.SaveChangesAsync(cancellationToken);
        }

        await memberships.SyncAsync(here, [.. people.Select(id => (id, placed.Contains(id)))], cancellationToken);
        await EndSignInsWithLostPowersAsync(before, placed);
    }

    /// <summary>
    /// Sends accounts the invitation to activate them (when e-mail is configured): stored in the e-mail outbox before
    /// this returns, so a request that answers has lost none.
    /// </summary>
    /// <param name="users">The users.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task InviteAsync(IReadOnlyCollection<User> users, CancellationToken cancellationToken)
    {
        if (outbox.IsEnabled)
        {
            await outbox.SendAsync([.. users.Select(user => AccountEmails.Invitation(user, emailOptions.Value.SiteUrl))], cancellationToken);
        }
    }

    /// <summary>
    /// Queues the notice to the owner that the password is being reset (when e-mail is configured): call it before the
    /// save that removes the password, which writes the notice with it (review R4-Q03), and <see cref="DiscardNotices"/>
    /// when that save is refused. A blocked account is told too (review R1-W03): blocking it first must not make the
    /// reset silent, the owner learns of it before anyone unblocks the account.
    /// </summary>
    /// <param name="user">The user.</param>
    public void QueuePasswordResetNotice(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (outbox.IsEnabled)
        {
            outbox.Enqueue(AccountEmails.PasswordReset(user, emailOptions.Value.SiteUrl));
        }
    }

    /// <summary>
    /// Queues the notice to the owner that the authenticator is being reset (when e-mail is configured; review R1-X02),
    /// like <see cref="QueuePasswordResetNotice"/>: before the first save of the reset, for a blocked account too.
    /// </summary>
    /// <param name="user">The user.</param>
    public void QueueAuthenticatorResetNotice(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (outbox.IsEnabled)
        {
            outbox.Enqueue(AccountEmails.AuthenticatorReset(user, emailOptions.Value.SiteUrl));
        }
    }

    /// <summary>
    /// Calls the owner of an account being unblocked to the activation, when the account awaits it (when e-mail is
    /// configured; review R1-A01): while it was blocked the notice of a password reset carried no call and an invitation
    /// was not sent at all, so nobody ever told the owner that a password has to be chosen. One that was never activated
    /// gets the invitation, one whose password was reset that notice, now with its call. Call it once the account is
    /// active again and before the save that unblocks it, which writes the e-mail, and <see cref="DiscardNotices"/> when
    /// that save is refused. Like a new invitation it forgets the wrong activation codes entered so far.
    /// </summary>
    /// <param name="user">The user (active again).</param>
    /// <returns>Whether an e-mail was queued.</returns>
    public bool QueueActivationCall(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.AwaitsActivation)
        {
            return false;
        }

        user.ResetActivationFailures();
        if (!outbox.IsEnabled)
        {
            return false;
        }

        // The activation proves the address; a sign-in tells of one even when the address was changed since.
        var activated = user.EmailConfirmed || user.LastSignInAt is not null;
        outbox.Enqueue(activated
            ? AccountEmails.PasswordReset(user, emailOptions.Value.SiteUrl)
            : AccountEmails.Invitation(user, emailOptions.Value.SiteUrl));
        return true;
    }

    /// <summary>
    /// Queues the notice to the former address that an administrator changed the e-mail of the account (review R4-Q03):
    /// call it before the save of the change, which writes the notice with it. Only an address the owner proved (the
    /// activation confirms it) learns the person and the new address; one nobody proved gets a notice that names neither
    /// (review R1-Y02: it got nothing, so its owner never heard of the change). A blocked account is told too (review R1-W03): an administrator who blocked the account, changed its address,
    /// unblocked it and reset its password sent the activation to the new address while the owner heard of nothing.
    /// </summary>
    /// <param name="user">The user (already with the new address).</param>
    /// <param name="previousEmail">The former address.</param>
    /// <param name="previousConfirmed">Whether the owner proved the former address.</param>
    public void QueueEmailChangedNotice(User user, string? previousEmail, bool previousConfirmed)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (outbox.IsEnabled && !string.IsNullOrEmpty(previousEmail)
            && !string.Equals(previousEmail, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            outbox.Enqueue(AccountEmails.EmailChanged(user, previousEmail, emailOptions.Value.SiteUrl, previousConfirmed, byAdministrator: true));
        }
    }

    /// <summary>
    /// Takes back the notices queued for a change that was refused.
    /// </summary>
    public void DiscardNotices() => outbox.Discard();

    /// <summary>
    /// Compares a stored optional text with a requested one the way the domain normalizes it (trimmed, empty means none).
    /// </summary>
    /// <param name="current">The stored value.</param>
    /// <param name="requested">The requested value.</param>
    /// <returns><see langword="true"/> when the values are the same.</returns>
    private static bool Same(string? current, string? requested)
        => string.Equals(
            string.IsNullOrWhiteSpace(current) ? null : current.Trim(),
            string.IsNullOrWhiteSpace(requested) ? null : requested.Trim(),
            StringComparison.Ordinal);

    /// <summary>
    /// Ends the sign-ins of the people whose saved positions or individual permissions no longer give them a platform-wide
    /// permission they had: an access token issued before still names it. Whoever holds it in another organization keeps
    /// their sign-ins; one of those that does not answer counts as not giving it. The acting person keeps the sign-in they
    /// act in — its requests are held to the database (<see cref="OrganizationMiddleware"/>) — and loses the others. Runs to
    /// its end even if the request was cancelled: the positions are saved.
    /// </summary>
    /// <param name="before">What the people held here before the save.</param>
    /// <param name="placed">Those with a position here now; the others are no members any more and hold nothing here.</param>
    /// <returns>A task.</returns>
    private async Task EndSignInsWithLostPowersAsync(IReadOnlyDictionary<Guid, IReadOnlySet<string>> before, List<Guid> placed)
    {
        var powerful = before.Where(static b => b.Value.Overlaps(OrganizationPermissions.PlatformWide)).Select(static b => b.Key).ToList();
        if (powerful.Count == 0)
        {
            return;
        }

        var now = await permissions.GetEffectivePermissionsAsync(powerful, CancellationToken.None);
        foreach (var id in powerful)
        {
            var held = placed.Contains(id) && now.TryGetValue(id, out var here) ? here : new HashSet<string>();
            var lost = before[id].Where(p => OrganizationPermissions.PlatformWide.Contains(p) && !held.Contains(p)).ToList();
            if (lost.Count == 0 || lost.TrueForAll((await accountPermissions.GetUnionAsync(id, CancellationToken.None)).Contains))
            {
                continue;
            }

            if (await db.Users.FirstOrDefaultAsync(u => u.Id == id, CancellationToken.None) is not { } user)
            {
                continue;
            }

            if (id == currentUser.Id)
            {
                await identity.EndOtherSessionsAsync(user);
            }
            else
            {
                await identity.InvalidateSessionsAsync(user);
            }
        }
    }
}
