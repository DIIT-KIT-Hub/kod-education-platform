using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Appeals.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// The refusals and the save of what the keeper of the appeals sets: the topics and the days nobody works.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Whether the user is a guest, who sets nothing.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class AppealCatalogDesk(OrganizationDbContext db, DocumentVisibility visibility, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a topic with a name another one has.
    /// </summary>
    public const string TopicTakenErrorCode = "appeal_topic_taken";

    /// <summary>
    /// The error code of a deletion of a topic appeals have.
    /// </summary>
    public const string TopicInUseErrorCode = "appeal_topic_in_use";

    /// <summary>
    /// The error code of one topic more than a database takes.
    /// </summary>
    public const string TopicLimitErrorCode = "appeal_topic_limit";

    /// <summary>
    /// The error code of a day that is in the calendar already.
    /// </summary>
    public const string DayTakenErrorCode = "non_working_day_taken";

    /// <summary>
    /// The error of a topic that does not exist in this organization's database.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TopicNotFound() => Error.NotFound(Texts.T("Тематику звернень не знайдено."));

    /// <summary>
    /// The error of a day that is not in this organization's calendar.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error DayNotFound() => Error.NotFound(Texts.T("Неробочий день не знайдено."));

    /// <summary>
    /// The error of a deletion of a topic appeals have.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error TopicInUse() => Error.Conflict(Texts.T("Цю тематику вже мають звернення, тому її не можна видалити. Зробіть її неактивною."), TopicInUseErrorCode);

    /// <summary>
    /// Changes a topic and saves it.
    /// </summary>
    /// <param name="topic">The topic, tracked.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<Result> SaveTopicAsync(AppealTopic topic, string action, Action change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return SaveAsync(change, () => audit.Add(action, nameof(AppealTopic), topic.Id.ToString(), $"«{topic.Name}»"), cancellationToken);
    }

    /// <summary>
    /// Changes a day nobody works and saves it.
    /// </summary>
    /// <param name="day">The day, tracked.</param>
    /// <param name="action">The audit action.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    public Task<Result> SaveDayAsync(NonWorkingDay day, string action, Action change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(day);
        return SaveAsync(change, () => audit.Add(action, nameof(NonWorkingDay), day.Id.ToString(), $"{day.Day:dd.MM.yyyy} «{day.Name}»"), cancellationToken);
    }

    /// <summary>
    /// Saves a change with its audit entry; what another request took meanwhile is refused by name.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="record">Audits it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The outcome.</returns>
    private async Task<Result> SaveAsync(Action change, Action record, CancellationToken cancellationToken)
    {
        if (visibility.IsGuest)
        {
            return Error.Forbidden();
        }

        return await DomainErrors.RunGuardedAsync(async () =>
        {
            change();
            record();
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                return Result.Success();
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, AppealConfiguration.TopicNameIndex))
            {
                return Error.Conflict(Texts.T("Тематика з такою назвою вже є."), TopicTakenErrorCode);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, AppealConfiguration.DayIndex))
            {
                return Error.Conflict(Texts.T("Цей день уже є в календарі."), DayTakenErrorCode);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception))
            {
                // An appeal took the topic between the check and the deletion.
                return TopicInUse();
            }
        });
    }
}
