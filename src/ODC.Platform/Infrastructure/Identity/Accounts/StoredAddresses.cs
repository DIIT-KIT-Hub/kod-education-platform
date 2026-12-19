using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// Brings the addresses of the accounts in line with the cabinet's rule (review R1-Z04 = R4-Z02): an account made before
/// the rule may keep the domain of another script as it was typed, so no sign-in or activation finds it any more. Every
/// start runs it, under its lock: an address that is not its own normalized form (<see cref="EmailAddress.Normalize"/>)
/// gets it — the same mailbox, so the account keeps whether the address is proven, its password and its sessions —, with
/// the keys Identity finds the account by, a new concurrency stamp (a request that loaded the account before loses its save
/// instead of writing the old address back) and an audit entry, one save per account; the organizations' copies follow the
/// save. What cannot be rewritten — a mailbox outside ASCII, an address another account has in its normalized form — is left
/// as it is and counted in one warning that names no address. Such an account is out of reach until an administrator gives
/// it another address: a lookup by its address finds the other account or none, and Identity refuses every save of it (a
/// taken or an invalid user name), so it neither signs in nor activates, and it cannot be blocked nor its sessions ended —
/// the warning says so (review round 10). The second run finds nothing to do.
/// </summary>
/// <remarks>
/// What being left means (review R1-A04). The typed address of an account whose normalized form another account has leads
/// to that other account, so its owner neither signs in nor activates it; two old spellings of one address lead to
/// neither. Identity's validators (a unique address, a user name of its characters) refuse every save of such an account
/// and of one with a mailbox outside ASCII, so blocking it, resetting its password and ending its sessions fail until an
/// administrator gives it another address on its card, which makes it an account like any other. None of them can come
/// from the cabinet itself, whose accounts were always created through those validators: only from a database written by
/// other means.
/// </remarks>
/// <param name="scopes">Creates the scope of each save.</param>
/// <param name="normalizer">The normalization Identity finds an account by.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class StoredAddresses(IServiceScopeFactory scopes, ILookupNormalizer normalizer, ILogger<StoredAddresses> logger)
{
    /// <summary>
    /// Rewrites the addresses that are not in their normalized form.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many accounts were rewritten and how many could not be.</returns>
    public async Task<(int Rewritten, int Skipped)> NormalizeAsync(CancellationToken cancellationToken)
    {
        List<(Guid Id, string Email, string? Target)> stale = [];
        Dictionary<string, int> holders = new(StringComparer.Ordinal);
        await using (var scope = scopes.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking()
                .Where(static u => u.Email != null)
                .OrderBy(static u => u.Id)
                .Select(static u => new { u.Id, Email = u.Email!, u.NormalizedEmail, u.NormalizedUserName })
                .AsAsyncEnumerable();
            await foreach (var account in accounts.WithCancellation(cancellationToken))
            {
                var target = EmailAddress.Normalize(account.Email);
                var key = normalizer.NormalizeEmail(account.Email)!;
                holders[key] = holders.GetValueOrDefault(key) + 1;
                if (target is null
                    || target != account.Email
                    || key != account.NormalizedEmail
                    || key != account.NormalizedUserName)
                {
                    stale.Add((account.Id, account.Email, target));
                }
            }
        }

        var rewritten = 0;
        var skipped = 0;
        foreach (var (id, email, target) in stale)
        {
            // Two accounts of one address (each was made under another spelling of the domain): which one is the owner's
            // is not for the server to say.
            if (target is null || holders[normalizer.NormalizeEmail(target)!] > 1 || !await RewriteAsync(id, email, target, cancellationToken))
            {
                skipped++;
                continue;
            }

            rewritten++;
        }

        if (rewritten > 0)
        {
            LogRewritten(logger, rewritten);
        }

        if (skipped > 0)
        {
            LogSkipped(logger, skipped);
        }

        return (rewritten, skipped);
    }

    /// <summary>
    /// Logs the rewritten addresses.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The e-mail addresses of {Count} account(s) were written in their normalized form (the domain in ASCII)")]
    private static partial void LogRewritten(ILogger logger, int count);

    /// <summary>
    /// Logs the addresses left as they are (never which).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">How many.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The e-mail addresses of {Count} account(s) are not in the form the cabinet keeps and could not be rewritten (a mailbox with characters outside ASCII, or another account has the address). Until an administrator changes the address on the user's card, such an account cannot sign in or be activated, no e-mail may reach it, and no change of it is saved: it cannot be blocked, its sessions cannot be ended and its password cannot be reset. To block one, change its address first (docs/DEPLOYMENT.md)")]
    private static partial void LogSkipped(ILogger logger, int count);

    /// <summary>
    /// Rewrites the address of one account, in a save of its own.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="email">The address it had when it was read.</param>
    /// <param name="target">Its normalized form.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it has the normalized form now.</returns>
    private async Task<bool> RewriteAsync(Guid id, string email, string target, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var user = await master.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null || user.Email != email)
        {
            // Changed meanwhile by another server that already serves requests: written by the rule then.
            return true;
        }

        user.RewriteEmail(target, normalizer.NormalizeEmail(target)!);
        scope.ServiceProvider.GetRequiredService<IAuditLogger>().Add(
            AuditActions.UserUpdated,
            nameof(User),
            id.ToString(),
            "Адресу електронної пошти записано у звичайному вигляді (домен — в ASCII-формі), скринька та сама",
            AuditTrail.Platform);
        try
        {
            await master.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Another request took the address or changed the account at this moment: the next start looks again.
            return false;
        }
    }
}
