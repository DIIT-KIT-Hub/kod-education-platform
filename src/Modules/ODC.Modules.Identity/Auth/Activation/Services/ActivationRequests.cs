using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Activation.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;

namespace ODC.Modules.Identity.Auth.Activation.Services;

/// <summary>
/// Closes the activation requests of an account whose e-mail changes (review R1-W01): a request is bound to the address
/// it was made for, and a code e-mailed there must open nothing once the address belongs to the account no more.
/// </summary>
/// <param name="db">The master database context (the caller's unit of work: the next save writes the closed requests).</param>
/// <param name="normalizer">Normalizes the addresses as Identity does (the activation keys its requests by them).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class ActivationRequests(MasterDbContext db, ILookupNormalizer normalizer, TimeProvider timeProvider) : IActivationRequests
{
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
        foreach (var request in await db.ActivationChallenges.Where(c => c.EmailHash == hash || c.UserId == id).ToListAsync(cancellationToken))
        {
            request.Close(now);
        }
    }
}
