using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Identity.Guards;

/// <summary>
/// What a person who types the address of an account learns of the other accounts of the cabinet (audit finding TEN-05):
/// one rule and one daily budget for the card of a user, the import and one's own profile (review SF-1: the profile told
/// of every account, of any organization, that it exists). The addresses of accounts are unique in the whole cabinet, so a
/// taken one has to be refused in the end; for an account the person may not see the answer only says that the address
/// cannot be used, is recorded in the platform's trail and counts against the day.
/// </summary>
/// <param name="db">The master database (the accounts).</param>
/// <param name="organization">The organization's database (the positions of an account found).</param>
/// <param name="context">The organization of the request.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="guards">Counts the refused addresses of a person.</param>
/// <param name="limits">How many a person may be refused in a day.</param>
/// <param name="audit">Records the refused addresses.</param>
public sealed class AccountAddresses(
    MasterDbContext db,
    OrganizationDbContext organization,
    OrganizationContext context,
    ICurrentUser currentUser,
    SignInGuardStore guards,
    IOptions<RateLimitOptions> limits,
    IAuditLogger audit)
{
    /// <summary>
    /// The error shown when an account the person may not see holds the typed address.
    /// </summary>
    public const string UnavailableMessage = "Цю адресу не можна використати. Якщо вона справді належить власнику цього облікового запису, зверніться до адміністратора платформи.";

    /// <summary>
    /// The error code of an address that cannot be used.
    /// </summary>
    public const string UnavailableCode = "address_unavailable";

    /// <summary>
    /// The error code of a person who used up the refused addresses of a day.
    /// </summary>
    public const string TooManyCode = "too_many_addresses";

    /// <summary>
    /// Checks that a typed address is free for an account. What the refusal of a taken one says depends on what the person
    /// may see anyway: a platform administrator, and whoever has the holder among the people of their organizations, is told
    /// that the user exists; for any other account — of another organization, or without a position anywhere — the answer
    /// only says that the address cannot be used (<see cref="RefuseAsync"/>). Call it last, once everything else of the
    /// change is valid and confirmed: a change refused for another reason tells nothing about its address.
    /// </summary>
    /// <param name="email">The normalized address.</param>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="operation">What is being done, for the audit entry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error or <see langword="null"/>.</returns>
    public async Task<Error?> CheckIsFreeAsync(string email, AdministrationScope scope, string operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(scope);
        if (await CheckLimitAsync(scope, cancellationToken) is { } spent)
        {
            return spent;
        }

        var normalized = email.ToUpperInvariant();
        var holder = await db.Users.AsNoTracking().Where(u => u.NormalizedEmail == normalized).Select(static u => (Guid?)u.Id).FirstOrDefaultAsync(cancellationToken);
        if (holder is not { } id)
        {
            return null;
        }

        return scope.IsCabinetWide || scope.Overlaps(await organization.StaffPositions.Where(p => p.UserId == id).Select(static p => p.OrganizationUnitId).ToListAsync(cancellationToken))
            ? Error.Conflict(Texts.T("Користувач із такою електронною поштою вже існує."))
            : await RefuseAsync(1, operation, cancellationToken) ?? Error.Conflict(Texts.T(UnavailableMessage), UnavailableCode);
    }

    /// <summary>
    /// Refuses further addresses to a person who used up the day's refusals (<see cref="RefuseAsync"/>): asked before an
    /// address is looked up, so a free and a taken one answer alike. A platform administrator sees every account and is not
    /// limited.
    /// </summary>
    /// <param name="scope">The administration scope of the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal or <see langword="null"/>.</returns>
    public async Task<Error?> CheckLimitAsync(AdministrationScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return !scope.IsCabinetWide && currentUser.Id is { } me && await guards.LockedUntilAsync(SignInGuardStore.ForeignAddressesKey(me), cancellationToken) is not null
            ? TooMany()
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
    public async Task<Error?> RefuseAsync(int count, string operation, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return TooMany();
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
        return passed ? TooMany() : null;
    }

    /// <summary>
    /// The refusal of any new address once the day's refusals are used up.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error TooMany()
        => new(TooManyCode, Texts.T("За останню добу забагато адрес не вдалося використати. Спробуйте завтра або зверніться до адміністратора платформи."), ErrorType.TooManyRequests);
}
