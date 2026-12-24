using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Profile.Queries.ListSignInLinks;

/// <summary>
/// Lists the providers the current user signs in with.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class ListSignInLinksHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<ListSignInLinksQuery, Result<IReadOnlyList<SignInLinkDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SignInLinkDto>>> HandleAsync(ListSignInLinksQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        return await db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == me)
            .OrderBy(static l => l.ProviderDisplayName)
            .ThenBy(static l => l.LoginProvider)
            .Select(static l => new SignInLinkDto(l.LoginProvider, l.ProviderDisplayName ?? l.LoginProvider))
            .ToListAsync(cancellationToken);
    }
}
