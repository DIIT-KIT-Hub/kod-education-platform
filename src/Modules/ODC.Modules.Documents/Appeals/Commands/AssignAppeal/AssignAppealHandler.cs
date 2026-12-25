using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.AssignAppeal;

/// <summary>
/// Gives an appeal to a unit and a person. Whoever carried it out before reads it no more, so what their notifications quote
/// of it goes too.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="domainEvents">Tells whose notifications lose their text.</param>
internal sealed class AssignAppealHandler(AppealDesk desk, DomainEvents domainEvents) : IRequestHandler<AssignAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(AssignAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealAssigned,
            async change =>
            {
                var appeal = change.Appeal;
                var former = appeal.ExecutorId;

                // What stays as it is needs no choice from the list: the unit may be beyond the user, the person on leave.
                var isKept = request.UnitId == appeal.ResponsibleUnitId && request.ExecutorId == former;
                if (!isKept && await desk.CheckAssignmentAsync(request.UnitId, request.ExecutorId, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                appeal.Assign(request.UnitId, request.ExecutorId, request.IsControlled, request.Note, change.UserId, change.Moment);
                if (former is { } person && person != request.ExecutorId)
                {
                    domainEvents.Raise(new ItemWithheld(appeal.Id, [person]));
                }

                return null;
            },
            cancellationToken);
    }
}
