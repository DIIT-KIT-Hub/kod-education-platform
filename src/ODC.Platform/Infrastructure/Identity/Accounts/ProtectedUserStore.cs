using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// The Identity user store (users, roles, claims, logins, tokens) with encrypted secret tokens: the authenticator (TOTP)
/// key and the recovery codes are never stored in plain text (see <see cref="UserTokenProtector"/>).
/// </summary>
/// <param name="context">The database context.</param>
/// <param name="protector">The token protector.</param>
/// <param name="describer">The error describer.</param>
internal sealed class ProtectedUserStore(MasterDbContext context, UserTokenProtector protector, IdentityErrorDescriber? describer = null)
    : UserOnlyStore<User, MasterDbContext, Guid, IdentityUserClaim<Guid>, IdentityUserLogin<Guid>, IdentityUserToken<Guid>>(context, describer)
{
    /// <inheritdoc />
    public override Task SetTokenAsync(User user, string loginProvider, string name, string? value, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return base.SetTokenAsync(user, loginProvider, name, protector.Protect(user.Id, loginProvider, name, value), cancellationToken);
    }

    /// <inheritdoc />
    public override Task<IdentityResult> UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        // The store attaches the account and marks every property changed: remember what it was, so the member copies
        // follow only real profile changes.
        MemberSync.RememberBefore(Context, user);
        return base.UpdateAsync(user, cancellationToken);
    }

    /// <inheritdoc />
    public override async Task<string?> GetTokenAsync(User user, string loginProvider, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return protector.Unprotect(user.Id, loginProvider, name, await base.GetTokenAsync(user, loginProvider, name, cancellationToken));
    }
}
