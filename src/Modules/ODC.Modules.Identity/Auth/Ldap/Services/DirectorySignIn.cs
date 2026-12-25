using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// Asks a directory whether a typed password is the person's. Every attempt does the same work there — one search by the
/// service account and one bind —, whether or not the address has an account that may sign in: where the typed password must
/// not be sent, a random one goes to an entry that does not exist. So neither the answers nor the time tell a stranger which
/// addresses the cabinet knows, and a directory that is down is down for everybody alike.
/// </summary>
/// <param name="client">Talks to the directories.</param>
/// <param name="accounts">Whose password is a directory's.</param>
/// <param name="secrets">The passwords of the service accounts.</param>
/// <param name="lane">How many are asked at once.</param>
/// <param name="options">The settings.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="throttle">Keeps repeated lines out of the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DirectorySignIn(
    ILdapClient client,
    DirectoryAccounts accounts,
    SsoSecrets secrets,
    LdapLane lane,
    IOptions<LdapOptions> options,
    TimeProvider timeProvider,
    LogThrottle throttle,
    ILogger<DirectorySignIn> logger)
{
    /// <summary>
    /// The code of the answer while a directory cannot be asked.
    /// </summary>
    public const string UnavailableCode = "directory_unavailable";

    /// <summary>
    /// Gets the turns of the attempts.
    /// </summary>
    public PasswordLane Turns => lane.Turns;

    /// <summary>
    /// Gets the limits of an address: stricter than those of the cabinet's own password, so the directory's lockout of the
    /// person is not reached from here.
    /// </summary>
    public SignInGuardLimits AddressLimits => options.Value.AddressLimits;

    /// <summary>
    /// The answer while a directory cannot be asked; there is no other way in instead.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error Unavailable()
        => new(UnavailableCode, Texts.T("Каталог вашої організації зараз не відповідає, тому пароль не вдалося перевірити. Спробуйте за кілька хвилин або зверніться до адміністратора."), ErrorType.Unavailable) { RetryAfter = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// The name of an attribute in the directory.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <returns>The name.</returns>
    public static string NameOf(DirectoryMailAttribute? attribute) => attribute == DirectoryMailAttribute.UserPrincipalName ? "userPrincipalName" : "mail";

    /// <summary>
    /// Checks a typed password.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="user">The account whose password it is to be, or <see langword="null"/> when the typed password must not be
    /// sent: the work is done and the answer is a refusal.</param>
    /// <param name="address">The typed address.</param>
    /// <param name="password">The typed password.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public async Task<DirectoryCheck> CheckAsync(IdentityProvider provider, User? user, string address, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(provider);
        if (LdapServer.Find(provider.Issuer) is not { } server || secrets.Read(provider) is not { Length: > 0 } secret)
        {
            return Fail("the password of the service account cannot be read");
        }

        var email = user?.Email ?? EmailAddress.Normalize(address) ?? address;
        var linked = user is null ? null : await accounts.FindSubjectAsync(provider, user, cancellationToken);
        var search = await client.FindAsync(server, new LdapAccount(provider.ClientIdentifier, secret), QueryOf(provider, linked, email), cancellationToken);
        if (search.Status != LdapStatus.Done)
        {
            return search.Status == LdapStatus.Unavailable
                ? new DirectoryCheck(LdapStatus.Unavailable, null, string.Empty, false)
                : Fail(search.Status == LdapStatus.NoBase ? "the base entry was not found" : "the service account was refused");
        }

        var (entry, reason) = Choose(search, user, linked, email);
        if (entry is null || password.Length == 0)
        {
            // An empty password never reaches a directory: it takes such a bind for an anonymous one and answers "success".
            var decoy = new LdapAccount($"cn=odc-{Guid.NewGuid():N},{provider.BaseDn}", Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
            var answered = await client.BindAsync(server, decoy, cancellationToken) != LdapStatus.Unavailable;
            return new DirectoryCheck(answered ? LdapStatus.Refused : LdapStatus.Unavailable, null, reason ?? "порожній пароль", true);
        }

        var status = await client.BindAsync(server, new LdapAccount(entry.Dn, password), cancellationToken);
        return status == LdapStatus.Done
            ? new DirectoryCheck(LdapStatus.Done, entry.Subject, string.Empty, true)
            : new DirectoryCheck(status, null, "неправильний пароль", true);
    }

    /// <summary>
    /// Waits until a refused attempt took as long as any other.
    /// </summary>
    /// <param name="started">When it began (<see cref="TimeProvider.GetTimestamp"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task PadAsync(long started, CancellationToken cancellationToken)
    {
        var remaining = options.Value.MinimumRequestDuration - timeProvider.GetElapsedTime(started);
        if (remaining > TimeSpan.Zero)
        {
            await Task.Delay(remaining, timeProvider, cancellationToken);
        }
    }

    /// <summary>
    /// The search of a person: by the identifier the account is linked with, so an address that moved in the directory moves
    /// no account; before the first sign-in by the address.
    /// </summary>
    /// <param name="provider">The directory.</param>
    /// <param name="linked">The identifier, or <see langword="null"/>.</param>
    /// <param name="email">The address.</param>
    /// <returns>The search.</returns>
    private static LdapQuery QueryOf(IdentityProvider provider, string? linked, string email)
    {
        var mail = NameOf(provider.MailAttribute);
        var (attribute, value) = (linked is null ? null : LdapSubject.Parse(linked)) ?? (mail, Encoding.UTF8.GetBytes(email));
        return new LdapQuery(provider.BaseDn ?? string.Empty, attribute, value, mail);
    }

    /// <summary>
    /// Takes the only person found, and only when they are the account's: the comparison is the cabinet's, since a directory
    /// may find <c>ivan@</c> by <c>iván@</c>.
    /// </summary>
    /// <param name="search">What was found.</param>
    /// <param name="user">The account, or <see langword="null"/>.</param>
    /// <param name="linked">The identifier the account is linked with.</param>
    /// <param name="email">The address.</param>
    /// <returns>The person, or the reason of the refusal.</returns>
    private static (LdapEntry? Entry, string? Reason) Choose(LdapSearch search, User? user, string? linked, string email)
    {
        if (user is null)
        {
            return (null, "пароль не перевірявся");
        }

        if (search.Entries is not [var entry])
        {
            return (null, search.Entries.Count == 0 ? "у каталозі немає такої людини" : "у каталозі кілька людей із цією адресою");
        }

        if (entry.Subject is null || entry.Dn.Length == 0)
        {
            return (null, "каталог не назвав постійного ідентифікатора людини");
        }

        if (linked is not null && entry.Subject != linked)
        {
            return (null, "у каталозі це інша людина");
        }

        // An account that awaits its activation is activated by this sign-in, so the directory must prove its address now.
        var mustProve = linked is null || user.AwaitsActivation;
        return mustProve && !entry.Addresses.Any(a => EmailAddress.Normalize(a) == email) ? (null, "адреса в каталозі інша") : (entry, null);
    }

    /// <summary>
    /// Logs a directory whose settings stop the sign-in.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="reason">What is wrong.</param>
    /// <param name="count">The attempts since the last line.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Nobody signs in with a directory: {Reason} ({Count} attempts since the last line)")]
    private static partial void LogMisconfigured(ILogger logger, string reason, int count);

    /// <summary>
    /// The outcome of a directory whose settings are wrong.
    /// </summary>
    /// <param name="reason">What the log is told.</param>
    /// <returns>The outcome.</returns>
    private DirectoryCheck Fail(string reason)
    {
        if (throttle.Count("ldap-misconfigured") is { } count)
        {
            LogMisconfigured(logger, reason, count);
        }

        return new DirectoryCheck(LdapStatus.Unavailable, null, string.Empty, false);
    }
}
