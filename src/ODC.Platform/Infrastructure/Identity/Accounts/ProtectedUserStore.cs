using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// The Identity user store (users, roles, claims, logins, tokens) with encrypted secret tokens: the authenticator (TOTP)
/// key and the recovery codes are never stored in plain text (see <see cref="UserTokenProtector"/>). Passkeys are the
/// cabinet's own entity (<see cref="Passkey"/>) instead of Identity's JSON column.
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

    /// <inheritdoc />
    public override async Task AddOrUpdatePasskeyAsync(User user, UserPasskeyInfo passkey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(passkey);
        if (await FindAsync(user.Id, passkey.CredentialId, cancellationToken) is { } existing)
        {
            existing.RecordUse(passkey.SignCount, passkey.IsBackedUp, existing.LastUsedAt ?? existing.CreatedAt);
            return;
        }

        Context.Passkeys.Add(new Passkey(
            user.Id,
            passkey.CredentialId,
            passkey.PublicKey,
            passkey.Name ?? string.Empty,
            passkey.SignCount,
            passkey.Transports,
            passkey.IsBackupEligible,
            passkey.IsBackedUp,
            passkey.CreatedAt));
    }

    /// <inheritdoc />
    public override async Task<IList<UserPasskeyInfo>> GetPasskeysAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var passkeys = await Context.Passkeys.AsNoTracking().Where(p => p.UserId == user.Id).OrderBy(static p => p.CreatedAt).ToListAsync(cancellationToken);
        return [.. passkeys.Select(Describe)];
    }

    /// <inheritdoc />
    public override async Task<User?> FindByPasskeyIdAsync(byte[] credentialId, CancellationToken cancellationToken)
        => await Context.Users.FirstOrDefaultAsync(u => Context.Passkeys.Any(p => p.UserId == u.Id && p.CredentialId == credentialId), cancellationToken);

    /// <inheritdoc />
    public override async Task<UserPasskeyInfo?> FindPasskeyAsync(User user, byte[] credentialId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return await FindAsync(user.Id, credentialId, cancellationToken) is { } passkey ? Describe(passkey) : null;
    }

    /// <inheritdoc />
    public override async Task RemovePasskeyAsync(User user, byte[] credentialId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await FindAsync(user.Id, credentialId, cancellationToken) is { } passkey)
        {
            Context.Passkeys.Remove(passkey);
        }
    }

    /// <summary>
    /// Describes a passkey as Identity knows it. The attestation is not kept: the cabinet asks for none.
    /// </summary>
    /// <param name="passkey">The passkey.</param>
    /// <returns>The description; its user verification was required when it was added.</returns>
    private static UserPasskeyInfo Describe(Passkey passkey)
        => new(
            passkey.CredentialId,
            passkey.PublicKey,
            passkey.CreatedAt,
            (uint)passkey.SignCount,
            passkey.Transports?.Split(' '),
            isUserVerified: true,
            passkey.IsBackupEligible,
            passkey.IsBackedUp,
            attestationObject: [],
            clientDataJson: [])
        {
            Name = passkey.Name,
        };

    /// <summary>
    /// Finds a passkey of an account.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="credentialId">The credential's identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The passkey, or <see langword="null"/>.</returns>
    private Task<Passkey?> FindAsync(Guid userId, byte[] credentialId, CancellationToken cancellationToken)
        => Context.Passkeys.FirstOrDefaultAsync(p => p.UserId == userId && p.CredentialId == credentialId, cancellationToken);
}
