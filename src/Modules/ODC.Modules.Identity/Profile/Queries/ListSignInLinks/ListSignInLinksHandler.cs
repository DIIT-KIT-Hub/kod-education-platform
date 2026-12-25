using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Persistence;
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

        var directories = await db.IdentityProviders.AsNoTracking()
            .Where(static p => p.Kind == IdentityProviderKind.Directory && p.IsEnabled)
            .Select(static p => p.Id)
            .ToListAsync(cancellationToken);
        var names = directories.ConvertAll(IdentityProvider.LoginProviderOf);
        return await db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == me)
            .OrderBy(static l => l.ProviderDisplayName)
            .ThenBy(static l => l.LoginProvider)
            .Select(l => new SignInLinkDto(l.LoginProvider, l.ProviderDisplayName ?? l.LoginProvider, names.Contains(l.LoginProvider)))
            .ToListAsync(cancellationToken);
    }
}
