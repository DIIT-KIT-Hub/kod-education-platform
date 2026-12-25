using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.ReportResolution;

/// <summary>
/// Takes a report about one's own part, or that of an absent colleague the user stands in for. The documents it names are
/// among those the user sees.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="visibility">Which documents the user sees.</param>
internal sealed class ReportResolutionHandler(OrganizationDbContext db, ResolutionDesk desk, DocumentVisibility visibility) : IRequestHandler<ReportResolutionCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ReportResolutionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await desk.ChangeAsync(
            request.Id,
            request.Revision,
            AuditActions.ResolutionReported,
            async (view, resolution) =>
            {
                var part = resolution.Assignees.FirstOrDefault(a => a.UserId == request.UserId);
                if (part is null || !view.MayReport(resolution, part))
                {
                    return Error.Forbidden(Texts.T("Від Вас зараз не очікують звіту за цим дорученням."));
                }

                var asked = request.Answers.Distinct().ToList();
                var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => asked.Contains(d.Id)), cancellationToken);
                if (asked.Contains(view.Document.Id) || await visible.CountAsync(cancellationToken) != asked.Count)
                {
                    return Error.Validation(Texts.T("Оберіть документи, які Ви бачите, крім самого документа з дорученням."));
                }

                resolution.Report(part, request.Text, asked, view.UserId, view.Moment);
                return null;
            },
            cancellationToken);
    }
}
