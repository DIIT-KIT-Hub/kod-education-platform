using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;

/// <summary>
/// Extends the deadline of an appeal.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class ExtendAppealHandler(AppealDesk desk) : IRequestHandler<ExtendAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(ExtendAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealExtended,
            async change =>
            {
                var calendar = await desk.GetCalendarAsync(cancellationToken);
                change.Appeal.Extend(request.DueOn, request.Reason, request.InformedOn, calendar, change.UserId, change.Moment);
                return null;
            },
            cancellationToken);
    }
}
