using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;

/// <summary>
/// Records that an appeal was returned; the letter itself is an ordinary outgoing document.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class ReturnAppealHandler(AppealDesk desk) : IRequestHandler<ReturnAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(ReturnAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealReturned,
            change =>
            {
                change.Appeal.Return(request.Reason, request.Day, request.Explanation, change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
