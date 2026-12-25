using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.AcceptReport;

/// <summary>
/// Accepts a report as the author of the resolution; that of the responsible person closes it, once nothing under it is
/// open.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class AcceptReportHandler(ResolutionDesk desk) : IRequestHandler<AcceptReportCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(AcceptReportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionAccepted,
            async (view, resolution) =>
            {
                if (!view.MayDecide(resolution))
                {
                    return Error.Forbidden(Texts.T("Приймати й повертати звіти може лише автор доручення, поки воно не закрите."));
                }

                if (resolution.Assignees.FirstOrDefault(a => a.UserId == request.UserId) is not { } part)
                {
                    return ResolutionDesk.NotFound();
                }

                if (part.Part == ResolutionPart.Responsible && await desk.CheckNothingOpenBelowAsync(view, resolution, cancellationToken) is { } refusal)
                {
                    return refusal;
                }

                resolution.Accept(part, view.UserId, view.Moment);
                return null;
            },
            cancellationToken);
    }
}
