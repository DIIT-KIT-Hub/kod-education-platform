using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.CreateAppealTopic;

/// <summary>
/// Adds a topic.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Saves the topics.</param>
internal sealed class CreateAppealTopicHandler(OrganizationDbContext db, AppealCatalogDesk desk) : IRequestHandler<CreateAppealTopicCommand, Result<Guid>>
{
    /// <inheritdoc />
    public Task<Result<Guid>> HandleAsync(CreateAppealTopicCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            if (await db.AppealTopics.CountAsync(cancellationToken) >= AppealTopic.MaxTopics)
            {
                return Error.Validation(Texts.T("В організації вже {0} тематик звернень. Видаліть непотрібні, щоб додати нову.", AppealTopic.MaxTopics), AppealCatalogDesk.TopicLimitErrorCode);
            }

            var topic = new AppealTopic(request.Name, request.SortOrder);
            var saved = await desk.SaveTopicAsync(topic, AuditActions.AppealTopicCreated, () => db.AppealTopics.Add(topic), cancellationToken);
            return saved.IsSuccess ? topic.Id : saved.Error;
        });
    }
}
