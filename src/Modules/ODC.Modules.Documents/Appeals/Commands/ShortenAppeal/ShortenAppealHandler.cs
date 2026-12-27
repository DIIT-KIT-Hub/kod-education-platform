using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;

/// <summary>
/// Shortens the deadline of an appeal.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class ShortenAppealHandler(AppealDesk desk) : IRequestHandler<ShortenAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(ShortenAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealShortened,
            change =>
            {
                change.Appeal.Shorten(request.DueOn, request.Reason, change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
