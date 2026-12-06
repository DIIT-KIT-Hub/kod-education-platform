using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Commands.SetLanguage;

/// <summary>
/// Saves the language in the current user's profile.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
internal sealed class SetLanguageHandler(MasterDbContext db, ICurrentUser currentUser) : IRequestHandler<SetLanguageCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(SetLanguageCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = currentUser.Id is { } me ? await db.Users.FirstOrDefaultAsync(u => u.Id == me, cancellationToken) : null;
        if (user is null)
        {
            return Error.Unauthorized();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            user.SetLanguage(request.Language);
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        });
    }
}
