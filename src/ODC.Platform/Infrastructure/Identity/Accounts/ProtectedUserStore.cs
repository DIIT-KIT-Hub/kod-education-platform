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
/// key and the recovery codes are never stored in plain text (see <see cref="UserTokenProtector"/>), and of the recovery
/// codes only hashes are (<see cref="RecoveryCodeSet"/>, audit AUTH-09). Passkeys are the cabinet's own entity
/// (<see cref="Passkey"/>) instead of Identity's JSON column.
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
    public override Task ReplaceCodesAsync(User user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(recoveryCodes);
        return SaveCodesAsync(user, RecoveryCodeSet.Of(recoveryCodes), cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Saved with the account's concurrency stamp (<see cref="AccountSaves"/>): of two requests with one code the second
    /// reads the codes again and finds it gone.
    /// </remarks>
    public override async Task<bool> RedeemCodeAsync(User user, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(code);
        if ((await ReadCodesAsync(user, cancellationToken)).Without(code) is not { } left)
        {
            return false;
        }

        await SaveCodesAsync(user, left, cancellationToken);
        return true;
    }

    /// <inheritdoc />
    public override async Task<int> CountCodesAsync(User user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        return (await ReadCodesAsync(user, cancellationToken)).Count;
    }

    /// <summary>
    /// Replaces the hash of the very same password by a stronger one (audit AUTH-07): one conditional statement that touches
    /// neither the security stamp — no sign-in ends — nor the concurrency stamp, and nothing at all when the password was
    /// changed or removed meanwhile. The request's copy of the account takes the new hash as the database's.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="former">The hash the password was checked against.</param>
    /// <param name="hash">The new hash.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task ReplacePasswordHashAsync(User user, string former, string hash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var replaced = await Context.Users
            .Where(u => u.Id == user.Id && u.PasswordHash == former)
            .ExecuteUpdateAsync(s => s.SetProperty(static u => u.PasswordHash, hash), cancellationToken);
        if (replaced == 0)
        {
            return;
        }

        user.PasswordHash = hash;
        var entry = Context.Entry(user);
        if (entry.State != EntityState.Detached)
        {
            var property = entry.Property(static u => u.PasswordHash);
            property.OriginalValue = hash;
            property.IsModified = false;
        }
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
    /// Reads the unused recovery codes of an account.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The codes.</returns>
    private async Task<RecoveryCodeSet> ReadCodesAsync(User user, CancellationToken cancellationToken)
        => RecoveryCodeSet.Parse(await GetTokenAsync(user, UserTokenProtector.IdentityProvider, UserTokenProtector.RecoveryCodes, cancellationToken));

    /// <summary>
    /// Keeps the unused recovery codes of an account; the next save of the account writes them.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="codes">The codes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private Task SaveCodesAsync(User user, RecoveryCodeSet codes, CancellationToken cancellationToken)
        => SetTokenAsync(user, UserTokenProtector.IdentityProvider, UserTokenProtector.RecoveryCodes, codes.Format(), cancellationToken);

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
