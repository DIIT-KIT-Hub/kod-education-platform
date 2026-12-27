using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;

/// <summary>
/// Counts the deadline by the very rules of the registration.
/// </summary>
/// <param name="desk">Reads the calendar.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetAppealDeadlineHandler(AppealDesk desk, TimeProvider timeProvider) : IRequestHandler<GetAppealDeadlineQuery, Result<AppealDeadlineDto>>
{
    /// <inheritdoc />
    public Task<Result<AppealDeadlineDto>> HandleAsync(GetAppealDeadlineQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync<AppealDeadlineDto>(async () =>
        {
            var today = DeadlineRules.DayOf(timeProvider.GetUtcNow());
            var received = request.ReceivedTime is { } time ? AppealDeadlines.MomentOf(request.ReceivedOn, time) : (DateTimeOffset?)null;
            var terms = new AppealTerms(request.Kind, request.ReceivedOn, received, request.IsSimple, request.IsUrgent);
            terms.Check(today);
            var calendar = await desk.GetCalendarAsync(cancellationToken);
            var deadline = AppealDeadlines.Of(terms, calendar);
            var isReturnable = !terms.IsInformationRequest;
            return new AppealDeadlineDto(
                deadline.Day,
                deadline.At,
                calendar.IsWorking(deadline.Day) ? null : calendar.OnOrBefore(deadline.Day),
                AppealDeadlines.RedirectBy(terms.Kind, terms.ReceivedOn, calendar),
                isReturnable ? AppealDeadlines.ReturnBy(AppealReturnReason.Improper, terms.ReceivedOn) : null,
                isReturnable ? AppealDeadlines.ReturnBy(AppealReturnReason.MissingData, terms.ReceivedOn) : null,
                AppealDeadlines.ExtensionNoticeBy(terms, calendar));
        });
    }
}
