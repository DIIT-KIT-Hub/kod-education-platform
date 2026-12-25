using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.ConfirmAcquaintance;

/// <summary>
/// Records the acknowledgement made by a click.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="recorder">Records acknowledgements.</param>
internal sealed class ConfirmAcquaintanceHandler(ICurrentUser currentUser, AcquaintanceRecorder recorder) : IRequestHandler<ConfirmAcquaintanceCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ConfirmAcquaintanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return currentUser.Id is { } me
            ? await recorder.AcknowledgeAsync(request.DocumentId, request.RoundId, me, request.FileSha256, null, cancellationToken)
            : Error.Unauthorized();
    }
}
