using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;

/// <summary>
/// Answers the current user's space and the limits of one save, from the settings the server enforces.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="quota">The quotas.</param>
/// <param name="options">The signing settings.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetSignedFileLimitsHandler(ICurrentUser currentUser, SignedFileQuota quota, IOptions<SigningOptions> options, TimeProvider timeProvider)
    : IRequestHandler<GetSignedFileLimitsQuery, Result<SignedFileLimitsDto>>
{
    /// <inheritdoc />
    public async Task<Result<SignedFileLimitsDto>> HandleAsync(GetSignedFileLimitsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var settings = options.Value.SignedFiles;
        var used = await quota.GetUsedAsync(me, timeProvider.GetUtcNow(), cancellationToken);
        return new SignedFileLimitsDto(used, settings.PersonQuota(), settings.MaxFiles(), settings.MaxSignature(), SaveSignedFileHandler.MaxFiles);
    }
}
