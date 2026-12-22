using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// Identity's user manager with two rules of the cabinet. A right password whose hash was made with fewer iterations is
/// hashed again without a new security stamp (audit AUTH-07: Identity's own rehash changes the stamp, so the first sign-in
/// after an update ended the person's sign-ins on every other device). And the recovery codes are random numbers of
/// <see cref="RecoveryCode.Bits"/> bits (audit AUTH-09).
/// </summary>
/// <param name="store">The user store.</param>
/// <param name="optionsAccessor">The Identity options.</param>
/// <param name="passwordHasher">The password hasher.</param>
/// <param name="userValidators">The validators of accounts.</param>
/// <param name="passwordValidators">The validators of passwords.</param>
/// <param name="keyNormalizer">The normalizer of lookups.</param>
/// <param name="errors">The error describer.</param>
/// <param name="services">The services (the request, whose cancellation token the queries take).</param>
/// <param name="logger">The logger.</param>
#pragma warning disable S6672 // The base class takes its own logger.
internal sealed class CabinetUserManager(
    IUserStore<User> store,
    IOptions<IdentityOptions> optionsAccessor,
    IPasswordHasher<User> passwordHasher,
    IEnumerable<IUserValidator<User>> userValidators,
    IEnumerable<IPasswordValidator<User>> passwordValidators,
    ILookupNormalizer keyNormalizer,
    IdentityErrorDescriber errors,
    IServiceProvider services,
    ILogger<UserManager<User>> logger)
    : AspNetUserManager<User>(store, optionsAccessor, passwordHasher, userValidators, passwordValidators, keyNormalizer, errors, services, logger)
#pragma warning restore S6672
{
    /// <inheritdoc />
    public override async Task<bool> CheckPasswordAsync(User user, string password)
    {
        ThrowIfDisposed();
        if (user is null || password is null || Store is not ProtectedUserStore accounts)
        {
            return await base.CheckPasswordAsync(user!, password!);
        }

        var result = await VerifyPasswordAsync(accounts, user, password);
        if (result == PasswordVerificationResult.SuccessRehashNeeded && user.PasswordHash is { } former)
        {
            await accounts.ReplacePasswordHashAsync(user, former, PasswordHasher.HashPassword(user, password), CancellationToken);
        }

        return result != PasswordVerificationResult.Failed;
    }

    /// <inheritdoc />
    protected override string CreateTwoFactorRecoveryCode() => RecoveryCode.New();
}
