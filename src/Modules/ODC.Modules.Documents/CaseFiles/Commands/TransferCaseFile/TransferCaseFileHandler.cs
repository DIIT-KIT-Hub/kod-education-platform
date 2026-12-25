using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;

/// <summary>
/// Marks the case as handed over.
/// </summary>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="time">The clock.</param>
internal sealed class TransferCaseFileHandler(CaseFileDesk desk, ICurrentUser currentUser, TimeProvider time) : IRequestHandler<TransferCaseFileCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(TransferCaseFileCommand request, CancellationToken cancellationToken)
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

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            found.Value.Transfer(me, time.GetUtcNow());
            desk.Record(AuditActions.CaseFileTransferred, found.Value);
            return await desk.SaveAsync(cancellationToken);
        });
    }
}
