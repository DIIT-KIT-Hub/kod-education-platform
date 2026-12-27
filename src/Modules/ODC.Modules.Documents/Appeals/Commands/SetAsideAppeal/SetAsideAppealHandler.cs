using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;

/// <summary>
/// Leaves an appeal without consideration; the one it repeats must be answered and read by the user.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
internal sealed class SetAsideAppealHandler(AppealDesk desk) : IRequestHandler<SetAsideAppealCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(SetAsideAppealCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealSetAside,
            async change =>
            {
                // The earlier appeal matters to a repeated one alone; it may have been named at the registration.
                var previous = request.Decision.Reason == AppealSetAsideReason.Repeated ? request.Decision.PreviousAppealId ?? change.Appeal.PreviousAppealId : null;
                if (previous is { } id && await desk.CheckPreviousAsync(id, change.Appeal, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                change.Appeal.SetAside(request.Decision with { PreviousAppealId = previous }, change.UserId, change.Moment);
                return null;
            },
            cancellationToken);
    }
}
