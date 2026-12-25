using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealFile;

/// <summary>
/// Takes a received document off an appeal.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class UnlinkAppealFileHandler(AppealDesk desk) : IRequestHandler<UnlinkAppealFileCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(UnlinkAppealFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealFileUnlinked,
            change =>
            {
                change.Appeal.UnlinkFile(request.DocumentId, change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
