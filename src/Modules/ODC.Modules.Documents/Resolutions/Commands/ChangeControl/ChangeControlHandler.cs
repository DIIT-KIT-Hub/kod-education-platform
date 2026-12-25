using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeControl;

/// <summary>
/// Takes a resolution under control or off it; one that is so already changes nothing.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class ChangeControlHandler(ResolutionDesk desk) : IRequestHandler<ChangeControlCommand, Result>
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

                resolution.SetControl(request.IsControlled);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
