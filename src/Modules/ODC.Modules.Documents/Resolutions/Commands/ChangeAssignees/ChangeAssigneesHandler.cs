using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;

/// <summary>
/// Changes who carries a resolution out. Whoever is taken off sees the document by it no more, and their notifications
/// about it lose their text.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="domainEvents">Tells whose notifications lose their text.</param>
internal sealed class ChangeAssigneesHandler(ResolutionDesk desk, DomainEvents domainEvents) : IRequestHandler<ChangeAssigneesCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeAssigneesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionAssigneesChanged,
            async (view, resolution) =>
            {
                if (!view.MayChange(resolution))
                {
                    return ResolutionDesk.CannotChange();
                }

                // Whoever is on it already stays, though they could not be given it anew.
                var present = resolution.Assignees.Select(static a => a.UserId).ToHashSet();
                if (await desk.CheckPeopleAsync(request.People.Select(static p => p.UserId).Where(id => !present.Contains(id)), cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                var removed = resolution.SetPeople(request.People, view.UserId, view.Moment, view.Tree.OpenUnder(resolution).Count > 0);
                if (removed.Count > 0)
                {
                    domainEvents.Raise(new ItemWithheld(resolution.Id, removed));
                }

                return null;
            },
            cancellationToken);
    }
}
