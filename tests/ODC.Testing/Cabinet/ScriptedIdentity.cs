using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Testing.Cabinet;

/// <summary>
/// An identity service whose answers the test sets and whose calls it records.
/// </summary>
/// <param name="db">The database (creating and updating users saves it).</param>
internal sealed class ScriptedIdentity(MasterDbContext db) : IIdentityService
{
    /// <summary>Gets or sets the authenticator code accepted by <see cref="VerifyAuthenticatorCodeAsync"/>.</summary>
    public string ValidCode { get; set; } = "123456";

    /// <summary>Gets or sets the recovery code accepted by <see cref="UseRecoveryCodeAsync"/>.</summary>
    public string ValidRecoveryCode { get; set; } = "AAAAA-11111";

    /// <summary>Gets or sets the result of the identity operations (validators, password rules).</summary>
    public Result Outcome { get; set; } = Result.Success();

    /// <summary>Gets or sets the number of recovery codes left.</summary>
    public int RecoveryCodesLeft { get; set; } = 7;

    /// <summary>Gets or sets the new recovery codes (none: their save failed).</summary>
    public IReadOnlyList<string> NewRecoveryCodes { get; set; } = ["AAAAA-11111", "BBBBB-22222"];

    /// <summary>Gets the calls in order (method name and user e-mail).</summary>
    public List<string> Calls { get; } = [];

    /// <summary>
    /// Gets or sets what <see cref="VerifyAuthenticatorCodeAsync"/> does besides answering (the real check may read the
    /// account again after a parallel change: review R1-Y01).
    /// </summary>
    public Func<User, Task>? DuringVerification { get; set; }

    /// <summary>
    /// Gets or sets what the save of <see cref="UpdateAsync(User, Func{Task{Result}})"/> does right before it is made
    /// (another request changing the account meanwhile), given the attempt's number from 1. A reset of the password or the
    /// authenticator and an end of the sessions call it too, right before their (first) save.
    /// </summary>
    public Func<int, Task>? BeforeSave { get; set; }

    /// <inheritdoc />
    public async Task<Result> CreateAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"Create {user.Email}");
        if (!Outcome.IsSuccess)
        {
            return Outcome;
        }

        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Outcome;
    }

    /// <inheritdoc />
    public async Task<Result> UpdateAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"Update {user.Email}");
        if (Outcome.IsSuccess)
        {
            user.NormalizedEmail = user.Email!.ToUpperInvariant();
            await db.SaveChangesAsync();
        }

        return Outcome;
    }

    /// <inheritdoc />
    public Task<Result> UpdateAsync(User user, Func<Task<Result>> change)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(change);
        return ChangeAsync(user, change, endsSessions: false);
    }

    /// <inheritdoc />
    public Task<Result> UpdateAndEndSessionsAsync(User user, Func<Task<Result>> change)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(change);
        return ChangeAsync(user, change, endsSessions: true);
    }

    /// <inheritdoc />
    public async Task<Result> RemovePasswordAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"RemovePassword {user.Email}");
        if (Outcome.IsSuccess)
        {
            // As Identity does: the password goes, the security stamp changes, and the account is saved.
            user.PasswordHash = null;
            await SaveStampAsync(user);
        }

        return Outcome;
    }

    /// <inheritdoc />
    public Task<Result> ChangePasswordAsync(User user, string currentPassword, string newPassword, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"ChangePassword {user.Email}");
        if (Outcome.IsSuccess)
        {
            // What a refused change added is taken back, so only a saved one shows.
            saving?.Invoke();
        }

        return Task.FromResult(Outcome);
    }

    /// <inheritdoc />
    public async Task<Result> ResetAuthenticatorAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"ResetAuthenticator {user.Email}");
        if (Outcome.IsSuccess)
        {
            await SaveStampAsync(user);
        }

        return Outcome;
    }

    /// <inheritdoc />
    public async Task InvalidateSessionsAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"InvalidateSessions {user.Email}");
        if (BeforeSave is { } before)
        {
            await before(1);
        }
    }

    /// <inheritdoc />
    public Task EndOtherSessionsAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"EndOtherSessions {user.Email}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<bool> VerifyAuthenticatorCodeAsync(User user, string code)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"Verify {user.Email}");
        if (DuringVerification is { } during)
        {
            await during(user);
        }

        return code == ValidCode;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> GenerateRecoveryCodesAsync(User user, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"GenerateRecoveryCodes {user.Email}");
        if (NewRecoveryCodes.Count > 0)
        {
            saving?.Invoke();
        }

        return Task.FromResult(NewRecoveryCodes);
    }

    /// <inheritdoc />
    public Task<bool> UseRecoveryCodeAsync(User user, string code, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"UseRecoveryCode {user.Email}");
        if (code != ValidRecoveryCode)
        {
            return Task.FromResult(false);
        }

        saving?.Invoke();
        return Task.FromResult(true);
    }

    /// <inheritdoc />
    public string NewAuthenticatorKey() => "JBSWY3DPEHPK3PXP";

    /// <inheritdoc />
    public Task<(AuthenticatorReplacementOutcome Outcome, IReadOnlyList<string> RecoveryCodes)> ReplaceAuthenticatorAsync(User user, AuthenticatorReplacement replacement, Action? saving = null)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(replacement);
        Calls.Add($"ReplaceAuthenticator {user.Email}");
        if (replacement.Code != ValidCode)
        {
            return Task.FromResult<(AuthenticatorReplacementOutcome, IReadOnlyList<string>)>((AuthenticatorReplacementOutcome.WrongCode, []));
        }

        saving?.Invoke();
        return Task.FromResult((AuthenticatorReplacementOutcome.Replaced, NewRecoveryCodes));
    }

    /// <inheritdoc />
    public Task<int> CountRecoveryCodesAsync(User user) => Task.FromResult(RecoveryCodesLeft);

    /// <inheritdoc />
    public Task UnlockAsync(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        Calls.Add($"Unlock {user.Email}");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Registers this service (and replaces the default one).
    /// </summary>
    /// <param name="services">The services.</param>
    public void Register(IServiceCollection services) => services.AddSingleton<IIdentityService>(this);

    /// <summary>
    /// Makes a change of an account and saves it, again on the account read again after a lost race.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <param name="change">Makes the change, or refuses it.</param>
    /// <param name="endsSessions">Whether the save sets a new security stamp too.</param>
    /// <returns>The result.</returns>
    private async Task<Result> ChangeAsync(User user, Func<Task<Result>> change, bool endsSessions)
    {
        // Like AccountSaves: a save that loses a race reads the account again and makes the change again on it, every
        // attempt in a transaction of its own.
        for (var attempt = 1; ; attempt++)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            var decided = await change();
            Calls.Add($"{(endsSessions ? "UpdateAndEndSessions" : "Update")} {user.Email}");
            if (!decided.IsSuccess)
            {
                return decided;
            }

            if (!Outcome.IsSuccess)
            {
                return Outcome;
            }

            if (BeforeSave is { } before)
            {
                await before(attempt);
            }

            try
            {
                user.NormalizedEmail = user.Email!.ToUpperInvariant();
                user.ConcurrencyStamp = Guid.NewGuid().ToString();
                user.SecurityStamp = endsSessions ? Guid.NewGuid().ToString() : user.SecurityStamp;
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return Outcome;
            }
            catch (DbUpdateConcurrencyException) when (attempt < 5)
            {
                await transaction.RollbackAsync();
                await db.Entry(user).ReloadAsync();
            }
        }
    }

    /// <summary>
    /// Saves the account with a new security stamp.
    /// </summary>
    /// <param name="user">The account.</param>
    /// <returns>A task.</returns>
    private async Task SaveStampAsync(User user)
    {
        if (BeforeSave is { } before)
        {
            await before(1);
        }

        user.SecurityStamp = Guid.NewGuid().ToString();
        await db.SaveChangesAsync();
    }
}
