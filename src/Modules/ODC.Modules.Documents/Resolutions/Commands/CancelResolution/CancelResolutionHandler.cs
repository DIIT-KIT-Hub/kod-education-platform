using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.CancelResolution;

/// <summary>
/// Calls a resolution off, once nothing under it is open. Its people see the document by it no more, so what their
/// notifications quote of the document goes too.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="domainEvents">Tells whose notifications lose their text.</param>
internal sealed class CancelResolutionHandler(ResolutionDesk desk, DomainEvents domainEvents) : IRequestHandler<CancelResolutionCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(CancelResolutionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionCancelled,
            async (view, resolution) =>
            {
                if (!view.MayChange(resolution))
                {
                    return ResolutionDesk.CannotChange();
                }

                if (await desk.CheckNothingOpenBelowAsync(view, resolution, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                resolution.Cancel(request.Reason, view.UserId, view.Moment);
                domainEvents.Raise(new ItemWithheld(resolution.Id, [.. resolution.Assignees.Select(static a => a.UserId)]));
                return null;
            },
            cancellationToken);
    }
}
