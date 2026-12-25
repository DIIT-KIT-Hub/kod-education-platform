using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;

/// <summary>
/// Takes an appeal back to work.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class ReopenAppealHandler(AppealDesk desk) : IRequestHandler<ReopenAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(ReopenAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealReopened,
            change =>
            {
                change.Appeal.Reopen(request.Reason, change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
