using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.RevokeMemberApiKey;

/// <summary>
/// Ends the key when the administrator sees it.
/// </summary>
/// <param name="administration">Which keys the administrator sees.</param>
/// <param name="ending">Ends a key.</param>
internal sealed class RevokeMemberApiKeyHandler(ApiKeyAdministration administration, ApiKeyEnding ending) : IRequestHandler<RevokeMemberApiKeyCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RevokeMemberApiKeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var keys = await administration.FindAsync(cancellationToken);
        if (!await keys.AnyAsync(k => k.Id == request.Id, cancellationToken))
        {
            return Error.NotFound();
        }

        await ending.EndAsync(request.Id, ApiKeyEnd.RevokedByAdministrator, cancellationToken);
        return Result.Success();
    }
}
