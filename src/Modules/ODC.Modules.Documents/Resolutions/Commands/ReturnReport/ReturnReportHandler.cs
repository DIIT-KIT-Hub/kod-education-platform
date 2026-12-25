using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ReturnReport;

/// <summary>
/// Returns a report as the author of the resolution: its part waits for the person again.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class ReturnReportHandler(ResolutionDesk desk) : IRequestHandler<ReturnReportCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ReturnReportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionReturned,
            (view, resolution) =>
            {
                if (!view.MayDecide(resolution))
                {
                    return Task.FromResult<Error?>(Error.Forbidden(Texts.T("Приймати й повертати звіти може лише автор доручення, поки воно не закрите.")));
                }

                if (resolution.Assignees.FirstOrDefault(a => a.UserId == request.UserId) is not { } part)
                {
                    return Task.FromResult<Error?>(ResolutionDesk.NotFound());
                }

                resolution.Return(part, request.Reason, view.UserId, view.Moment);
                return Task.FromResult<Error?>(null);
            },
            cancellationToken);
    }
}
