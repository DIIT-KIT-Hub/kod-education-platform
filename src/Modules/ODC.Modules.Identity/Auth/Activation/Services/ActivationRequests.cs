using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Activation.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Identity.Auth.Activation.Services;

/// <summary>
/// Closes the activation requests of an account whose e-mail changes (review R1-W01): a request is bound to the address
/// it was made for, and a code e-mailed there must open nothing once the address belongs to the account no more. The
/// requests are closed by one statement inside the transaction of the change, under the address's lock the activation
/// takes (<see cref="AccountActivationService"/>), never as tracked entities: a check of a code counting itself in between
/// changed their row version, and the change of the address lost its save for no reason of its own (review R1-X02).
/// </summary>
/// <param name="db">The master database context (the caller's transaction).</param>
/// <param name="normalizer">Normalizes the addresses as Identity does (the activation keys its requests by them).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ActivationRequests(MasterDbContext db, ILookupNormalizer normalizer, TimeProvider timeProvider) : IActivationRequests
{
    /// <summary>
    /// Takes the transaction's advisory lock of an address: code requests, code checks and the change of the account that
    /// holds the address run one at a time (PostgreSQL; other providers run without it).
    /// </summary>
    /// <param name="db">The master database context, inside a transaction.</param>
    /// <param name="emailHash">The stored form of the address (<see cref="AccountActivationService.HashEmail"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static async Task LockAsync(MasterDbContext db, string emailHash, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({emailHash}, 0))", cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task LockAddressAsync(string? email, CancellationToken cancellationToken)
    {
        RequireTransaction();
        if (normalizer.NormalizeEmail(email) is { Length: > 0 } normalized)
        {
            await LockAsync(db, AccountActivationService.HashEmail(normalized), cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task CloseForChangedEmailAsync(User user, string? previousEmail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        var before = normalizer.NormalizeEmail(previousEmail);
        var after = normalizer.NormalizeEmail(user.Email);
        if (string.IsNullOrEmpty(before) || string.Equals(before, after, StringComparison.Ordinal))
        {
            return;
        }

        // Every request of the former address (those of other browsers too, which name no account until their code is
        // entered) and every request already bound to the account. Closed, not deleted: the address keeps its limits.
        var hash = AccountActivationService.HashEmail(before);
        var id = user.Id;
        var now = timeProvider.GetUtcNow();
        RequireTransaction();
        await LockAsync(db, hash, cancellationToken);

        // ActivationChallenge.Close as one statement: the code ends, a password step still open is over.
        await db.ActivationChallenges
            .Where(c => c.EmailHash == hash || c.UserId == id)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(static c => c.CodeEndedAt, c => c.CodeEndedAt ?? now)
                    .SetProperty(static c => c.ExpiresAt, c => c.VerifiedAt != null && c.ExpiresAt > now ? now : c.ExpiresAt),
                cancellationToken);
    }

    /// <summary>
    /// Refuses to work outside a transaction: the requests would stay closed though the change of the address was refused,
    /// and the address's lock would end before the change is saved.
    /// </summary>
    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The activation requests of a changed address are closed inside the transaction of the change.");
        }
    }
}
