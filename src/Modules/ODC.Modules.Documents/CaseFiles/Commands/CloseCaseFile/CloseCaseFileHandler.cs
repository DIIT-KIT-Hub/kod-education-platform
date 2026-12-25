using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;

/// <summary>
/// Closes the case once the work on all its documents is over.
/// </summary>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class CloseCaseFileHandler(CaseFileDesk desk, ICurrentUser currentUser, TimeProvider time) : IRequestHandler<CloseCaseFileCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CloseCaseFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindKeptAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        if (await desk.FindUnfinishedAsync([caseFile.Id], cancellationToken) is { } unfinished)
        {
            return CaseFileDesk.Unfinished(unfinished);
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            caseFile.Close(me, time.GetUtcNow());
            desk.Record(AuditActions.CaseFileClosed, caseFile);
            return await desk.SaveAsync(cancellationToken);
        });
    }
}
