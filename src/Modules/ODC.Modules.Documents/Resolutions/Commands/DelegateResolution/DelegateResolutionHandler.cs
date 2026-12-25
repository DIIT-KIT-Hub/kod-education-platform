using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.DelegateResolution;

/// <summary>
/// Writes a resolution under the one its responsible person carries out. A change of that one meanwhile, its closing above
/// all, makes the save lose the race: a closed resolution never gets an open one under it.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class DelegateResolutionHandler(ResolutionDesk desk) : IRequestHandler<DelegateResolutionCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(DelegateResolutionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (var view, var resolution))
        {
            return ResolutionDesk.NotFound();
        }

        return view.MayDelegate(resolution)
            ? await desk.AddAsync(view, resolution, request.Draft, AuditActions.ResolutionDelegated, cancellationToken)
            : Error.Forbidden(Texts.T("Передати доручення далі може лише відповідальна за нього людина, поки воно не закрите."));
    }
}
