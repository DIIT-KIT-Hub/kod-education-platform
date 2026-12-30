using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Keeps whoever has just signed in on a device new to the account from putting its owner out: until
/// <see cref="SessionLifetimeOptions.FreshDevicePeriod"/> has passed since the first sign-in there, a sign-in ends no other
/// one whose device the account knew earlier — one from the list, all of them, nor by a new password or a new authenticator,
/// which end them too. A password and a code taken from the owner therefore leave them their own devices, where they end the
/// stranger's sign-in.
/// </summary>
/// <remarks>
/// Only the earlier device counts, so the sign-ins of newer devices are always ended from an older one, and somebody with a
/// single sign-in is refused nothing. An earlier sign-in protects itself no longer than it stands (an hour without its
/// owner, twelve in all); an administrator ends all of a person's sign-ins at any time.
/// </remarks>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="httpContextAccessor">The current request (its token names the sign-in).</param>
/// <param name="options">The lifetime of a sign-in and of a new device.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class FreshSignIns(
    MasterDbContext db,
    ICurrentUser currentUser,
    IHttpContextAccessor httpContextAccessor,
    IOptions<SessionLifetimeOptions> options,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of the refusal.
    /// </summary>
    public const string RefusalCode = "fresh_sign_in";

    /// <summary>
    /// Until when a sign-in ends no other one of an earlier device.
    /// </summary>
    /// <param name="deviceSince">When the account first signed in on its device; <see langword="null"/>: before that was kept.</param>
    /// <returns>The moment, or <see langword="null"/> when the device is no longer new.</returns>
    public DateTimeOffset? FreshUntil(DateTimeOffset? deviceSince)
        => deviceSince + options.Value.FreshDevicePeriod is { } until && until > timeProvider.GetUtcNow() ? until : null;

    /// <summary>
    /// Whether a sign-in may end another one of the same account.
    /// </summary>
    /// <param name="deviceSince">When the account first signed in on the device of the one that ends.</param>
    /// <param name="otherSince">When it did on the device of the other one.</param>
    /// <returns>The answer.</returns>
    public bool MayEnd(DateTimeOffset? deviceSince, DateTimeOffset? otherSince) => FreshUntil(deviceSince) is null || otherSince >= deviceSince;

    /// <summary>
    /// Refuses the end of the other sign-ins of the current user while the sign-in of the request is too fresh for it. A request
    /// whose own sign-in is gone is refused nothing here: the save of the change asks whether it stands.
    /// </summary>
    /// <param name="signInId">The one to end, or <see langword="null"/> for all the others.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when they may be ended.</returns>
    public async Task<Error?> FindRefusalAsync(Guid? signInId, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me || httpContextAccessor.HttpContext?.User.SignInId is not { } current)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        var standing = await db.RefreshTokenFamilies.AsNoTracking()
            .Where(f => f.UserId == me && f.ExpiresAt > now && db.Users.Any(u => u.Id == me && u.SecurityStamp == f.SecurityStamp))
            .Select(static f => new { f.Id, f.DeviceSince })
            .ToListAsync(cancellationToken);
        if (standing.Find(f => f.Id == current) is not { } own
            || FreshUntil(own.DeviceSince) is not { } until
            || !standing.Exists(f => f.Id != current && (signInId is null || f.Id == signInId) && !MayEnd(own.DeviceSince, f.DeviceSince)))
        {
            return null;
        }

        var moment = TimeZoneInfo.ConvertTime(until, KyivTime.Zone).ToString("d MMMM, HH:mm", CultureInfo.CurrentCulture);
        return new Error(
            RefusalCode,
            Texts.T("Ви нещодавно вперше ввійшли на цьому пристрої, тому завершити звідси давніші сеанси можна буде після {0}. Зробіть це на пристрої, яким користуєтеся давно, або зверніться до адміністратора.", moment),
            ErrorType.Forbidden);
    }
}
