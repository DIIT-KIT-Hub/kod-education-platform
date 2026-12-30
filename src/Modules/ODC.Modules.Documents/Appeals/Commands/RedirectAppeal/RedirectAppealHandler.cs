using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;

/// <summary>
/// Records that an appeal was sent on; the letter itself is an ordinary outgoing document.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class RedirectAppealHandler(AppealDesk desk) : IRequestHandler<RedirectAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(RedirectAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealRedirected,
            async change =>
            {
                var calendar = await desk.GetCalendarAsync(cancellationToken);
                change.Appeal.Redirect(request.Addressee, request.Day, request.InformedOn, request.Note, calendar, change.UserId, change.Moment, request.Time);
                return null;
            },
            cancellationToken);
    }
}
