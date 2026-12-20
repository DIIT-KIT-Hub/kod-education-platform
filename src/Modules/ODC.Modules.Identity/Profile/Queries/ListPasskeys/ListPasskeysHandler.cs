using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListPasskeys;

/// <summary>
/// Lists the passkeys of the current user, the oldest first.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListPasskeysHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<ListPasskeysQuery, Result<IReadOnlyList<PasskeyDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<PasskeyDto>>> HandleAsync(ListPasskeysQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await db.Passkeys.AsNoTracking()
            .Where(p => p.UserId == me)
            .OrderBy(static p => p.CreatedAt)
            .ThenBy(static p => p.Id)
            .Select(static p => new PasskeyDto(p.Id, p.Name, p.IsBackedUp, p.CreatedAt, p.LastUsedAt))
            .ToListAsync(cancellationToken);
    }
}
