using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.DeleteAppealTopic;

/// <summary>
/// Deletes a topic unless an appeal has it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Saves the topics.</param>
internal sealed class DeleteAppealTopicHandler(OrganizationDbContext db, AppealCatalogDesk desk) : IRequestHandler<DeleteAppealTopicCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(DeleteAppealTopicCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var topic = await db.AppealTopics.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (topic is null)
        {
            return AppealCatalogDesk.TopicNotFound();
        }

        return await db.Appeals.AnyAsync(a => a.TopicId == topic.Id, cancellationToken)
            ? AppealCatalogDesk.TopicInUse()
            : await desk.SaveTopicAsync(topic, AuditActions.AppealTopicDeleted, () => db.AppealTopics.Remove(topic), cancellationToken);
    }
}
