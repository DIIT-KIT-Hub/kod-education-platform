using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;

/// <summary>
/// Marks an appeal to be returned; it stays open with its own deadline.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class PlanAppealReturnHandler(AppealDesk desk) : IRequestHandler<PlanAppealReturnCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(PlanAppealReturnCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealReturnPlanned,
            change =>
            {
                change.Appeal.PlanReturn(request.Reason, change.UserId, change.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
