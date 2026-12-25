using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.MoveResolutionDue;

/// <summary>
/// Moves the last day of a resolution, never past that of the one above it nor before those under it, and keeps the change
/// with its reason.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class MoveResolutionDueHandler(OrganizationDbContext db, ResolutionDesk desk) : IRequestHandler<MoveResolutionDueCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MoveResolutionDueCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionDueMoved,
            async (view, resolution) =>
            {
                if (!view.MayChange(resolution))
                {
                    return ResolutionDesk.CannotChange();
                }

                var (day, refusal) = await desk.FindDueAsync(request.Day, request.WorkingDays, view.Moment, cancellationToken);
                if (refusal is not null)
                {
                    return refusal;
                }

                if (day is not { } dueOn)
                {
                    return Error.Validation(Texts.T("Вкажіть новий строк."), ResolutionDesk.DueErrorCode);
                }

                var latestBelow = view.Tree.OpenUnder(resolution).Max(static r => r.DueOn);
                var change = resolution.MoveDue(dueOn, request.Reason, view.UserId, view.Moment, view.Tree.Find(resolution.ParentId), latestBelow);
                db.ResolutionDueChanges.Add(change);
                return null;
            },
            cancellationToken);
    }
}
