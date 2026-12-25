using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UnlinkAppealAnswer;

/// <summary>
/// Takes the chosen answer off.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class UnlinkAppealAnswerHandler(AppealDesk desk) : IRequestHandler<UnlinkAppealAnswerCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(UnlinkAppealAnswerCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.CarryOutAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealAnswerUnlinked,
            static change =>
            {
                change.Appeal.UnlinkAnswer(change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
