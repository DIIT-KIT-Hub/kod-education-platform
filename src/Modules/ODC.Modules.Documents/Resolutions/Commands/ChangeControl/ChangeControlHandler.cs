using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// Takes a resolution under control or off it and keeps who did it and why; one that is so already changes nothing.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class ChangeControlHandler(OrganizationDbContext db, ResolutionDesk desk) : IRequestHandler<ChangeControlCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ChangeControlCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionControlChanged,
            (view, resolution) =>
            {
                if (!view.MayChange(resolution))
                {
                    return Task.FromResult<Error?>(ResolutionDesk.CannotChange());
                }

                if (resolution.SetControl(request.IsControlled, request.Reason, view.UserId, view.Moment) is { } change)
                {
                    db.ResolutionControlChanges.Add(change);
                }

                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
