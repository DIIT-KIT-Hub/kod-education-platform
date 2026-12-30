using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CloseAppeal;

/// <summary>
/// Closes an appeal.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class CloseAppealHandler(AppealDesk desk) : IRequestHandler<CloseAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(CloseAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealClosed,
            change =>
            {
                change.Appeal.Close(request.Outcome, request.AnsweredOn, request.Note, change.UserId, change.Moment, request.AnsweredTime);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
