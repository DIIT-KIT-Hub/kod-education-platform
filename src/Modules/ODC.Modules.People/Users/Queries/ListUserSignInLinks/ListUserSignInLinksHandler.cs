using Microsoft.EntityFrameworkCore;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ListUserSignInLinks;

/// <summary>
/// Lists the providers an account signs in with, for whoever manages its security.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="directory">The user administration rules.</param>
internal sealed class ListUserSignInLinksHandler(MasterDbContext db, UserDirectory directory) : IRequestHandler<ListUserSignInLinksQuery, Result<IReadOnlyList<UserSignInLinkDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<UserSignInLinkDto>>> HandleAsync(ListUserSignInLinksQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await directory.LoadForSecurityAsync(request.Id, cancellationToken);
        if (!user.IsSuccess)
        {
            // An erased account is changed by nobody (review R5-D03), and its links went with the erasure: the card of one
            // reads an empty list instead of the refusal of a change.
            if (user.Error.Code == UserDirectory.ErasedAccountCode)
            {
                return Result<IReadOnlyList<UserSignInLinkDto>>.Success([]);
            }

            return user.Error;
        }

        var id = user.Value.Id;
        return await db.UserLogins.AsNoTracking()
            .Where(l => l.UserId == id)
            .OrderBy(static l => l.ProviderDisplayName)
            .ThenBy(static l => l.LoginProvider)
            .Select(static l => new UserSignInLinkDto(l.LoginProvider, l.ProviderDisplayName ?? l.LoginProvider))
            .ToListAsync(cancellationToken);
    }
}
