using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Notifications.Notifications.EventHandlers;

/// <summary>
/// Tells the owner of an export or an import that took a while what became of it, and marks what they were told read once
/// they looked at it. The notification names the data, never the file: its name is the owner's own words. A checked import
/// that was confirmed since asks for nothing any more, so a late delivery tells nothing of it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="notifier">Creates the notifications.</param>
internal sealed class JobNotifications(OrganizationDbContext db, INotifier notifier) : IDomainEventHandler<JobFinished>, IDomainEventHandler<JobSeen>
{
    /// <inheritdoc />
    public async Task HandleAsync(JobFinished domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var id = domainEvent.JobId;
        var job = await db.Set<BackgroundJob>().AsNoTracking().Where(j => j.Id == id).Select(static j => new { j.State, j.Language }).FirstOrDefaultAsync(cancellationToken);
        if (job is null)
        {
            return;
        }

        if (domainEvent.Outcome != JobOutcome.AwaitingConfirmation)
        {
            await notifier.SettleAsync(id, NotificationKind.ImportReady, [], cancellationToken);
        }
        else if (job.State != JobState.AwaitingConfirmation)
        {
            return;
        }

        var draft = new NotificationDraft(KindOf(domainEvent), null, id, NameOf(domainEvent.Kind, job.Language), null, $"/exchange/{id}");
        await notifier.NotifyAsync(draft, [domainEvent.UserId], cancellationToken);
    }

    /// <inheritdoc />
    public Task HandleAsync(JobSeen domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return notifier.MarkReadAsync(domainEvent.UserId, domainEvent.JobId, cancellationToken);
    }

    /// <summary>
    /// What an outcome is told as.
    /// </summary>
    /// <param name="finished">The event.</param>
    /// <returns>The kind of the notification.</returns>
    private static NotificationKind KindOf(JobFinished finished) => (finished.Direction, finished.Outcome) switch
    {
        (JobDirection.Export, JobOutcome.Succeeded) => NotificationKind.ExportReady,
        (JobDirection.Export, _) => NotificationKind.ExportFailed,
        (_, JobOutcome.AwaitingConfirmation) => NotificationKind.ImportReady,
        (_, JobOutcome.Succeeded) => NotificationKind.ImportFinished,
        _ => NotificationKind.ImportFailed,
    };

    /// <summary>
    /// Names the data in the language the job was ordered in.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="language">The language.</param>
    /// <returns>The name.</returns>
    private static string NameOf(string kind, string language)
    {
        var current = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Languages.CultureOf(language));
            return JobSubject.Of(kind);
        }
        finally
        {
            CultureInfo.CurrentUICulture = current;
        }
    }
}
