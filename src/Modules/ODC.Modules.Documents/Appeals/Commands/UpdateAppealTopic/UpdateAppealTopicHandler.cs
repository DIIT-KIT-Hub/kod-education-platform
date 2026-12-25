using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.UpdateAppealTopic;

/// <summary>
/// Changes a topic; the appeals that have it show its new name.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Saves the topics.</param>
internal sealed class UpdateAppealTopicHandler(OrganizationDbContext db, AppealCatalogDesk desk) : IRequestHandler<UpdateAppealTopicCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(UpdateAppealTopicCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var topic = await db.AppealTopics.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        return topic is null
            ? AppealCatalogDesk.TopicNotFound()
            : await desk.SaveTopicAsync(topic, AuditActions.AppealTopicUpdated, () => topic.Change(request.Name, request.SortOrder, request.IsActive), cancellationToken);
    }
}
