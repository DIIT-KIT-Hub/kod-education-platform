using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeApiKey;

/// <summary>
/// Ends the key when it is the person's own; one ended before stays as it is.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="ending">Ends a key.</param>
internal sealed class RevokeApiKeyHandler(MasterDbContext db, ICurrentUser currentUser, ApiKeyEnding ending) : IRequestHandler<RevokeApiKeyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeApiKeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await db.ApiKeys.AnyAsync(k => k.Id == request.Id && k.UserId == currentUser.Id, cancellationToken))
        {
            return Error.NotFound();
        }

        await ending.EndAsync(request.Id, ApiKeyEnd.Revoked, cancellationToken);
        return Result.Success();
    }
}
