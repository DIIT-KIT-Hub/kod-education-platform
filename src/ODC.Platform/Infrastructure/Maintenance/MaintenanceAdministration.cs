using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Persistence.Configurations;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Plans, changes and ends the maintenance of the cabinet (ADR 0011) for the administration's page and the operator's
/// command alike. Every change is saved with its entry in the platform's audit trail; after the save this process and the
/// others learn of it, the open pages are told and the platform's administrators get an e-mail. What comes after the
/// save never fails the change.
/// </summary>
/// <param name="master">The master database.</param>
/// <param name="audit">The audit log, for a signed-in administrator.</param>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="scopes">Creates the scopes of the system's work and of the e-mails.</param>
/// <param name="options">The settings.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
/// <param name="live">Tells the open pages (nobody in a container without them).</param>
public sealed partial class MaintenanceAdministration(
    MasterDbContext master,
    IAuditLogger audit,
    MaintenanceState state,
    IServiceScopeFactory scopes,
    IOptions<MaintenanceOptions> options,
    TimeProvider timeProvider,
    ILogger<MaintenanceAdministration> logger,
    ILiveMessages? live = null)
{
    /// <summary>
    /// The error code of a window planned while another one is open.
    /// </summary>
    public const string ExistsCode = "maintenance_exists";

    /// <summary>
    /// The error code of a change of a window that is over.
    /// </summary>
    public const string EndedCode = "maintenance_ended";

    /// <summary>
    /// The error code of a bypass asked for while no maintenance is on.
    /// </summary>
    public const string NotActiveCode = "maintenance_not_active";

    /// <summary>
    /// The message that has the open pages ask for the maintenance again.
    /// </summary>
    internal const string LiveMethod = "MaintenanceChanged";

    /// <summary>
    /// The longest an administrator's request waits for its e-mails to be written down: the servers' pools are open, so
    /// only an organization that does not answer takes longer.
    /// </summary>
    private static readonly TimeSpan RequestEmailLimit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The same for the operator's command, which nobody's request waits for and which opens every organization's
    /// database for the first time: five seconds cut it off on a developer's machine, and no administrator was told.
    /// </summary>
    private static readonly TimeSpan CommandEmailLimit = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Plans a maintenance, or begins one at once.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The window's identifier; 409 <see cref="ExistsCode"/> while another one is open.</returns>
    public async Task<Result<Guid>> ScheduleAsync(MaintenancePlan plan, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        // A window the clock ended a moment ago still holds the place of the open one.
        await MaintenanceSettlement.SettleAsync(scopes, timeProvider, cancellationToken);
        if (await master.MaintenanceWindows.AnyAsync(static w => w.IsOpen, cancellationToken))
        {
            return Exists();
        }

        var now = timeProvider.GetUtcNow();
        if (FindTooEarly(plan, now) is { } early)
        {
            return early;
        }

        MaintenanceWindow window;
        try
        {
            window = new MaintenanceWindow(
                plan.Mode,
                Utc(plan.StartsAt) ?? now,
                plan.EndsAt.ToUniversalTime(),
                Utc(plan.AnnouncedFrom) is { } announced && announced > now ? announced : now,
                plan.EndsAutomatically,
                plan.MessageUk,
                plan.MessageEn,
                actorId,
                now,
                options.Value.LongestWindow);
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }

        master.MaintenanceWindows.Add(window);
        Record(window, AuditActions.MaintenanceScheduled, actorId, now);
        var begun = RecordStart(window, actorId, now);
        if (await SaveAsync(cancellationToken) is { } error)
        {
            return error;
        }

        await TellAsync(window, begun ? MaintenanceStep.Started : MaintenanceStep.Scheduled, actorId);
        return window.Id;
    }

    /// <summary>
    /// Changes an open window; once it has begun its start and its announcement stand.
    /// </summary>
    /// <param name="id">The window.</param>
    /// <param name="plan">The new plan.</param>
    /// <param name="revision">The state the change was made from.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>404 for an unknown window, 409 <see cref="EndedCode"/> for one that is over, 409 <c>concurrency</c> when
    /// somebody changed it meanwhile.</returns>
    public async Task<Result> ChangeAsync(Guid id, MaintenancePlan plan, int revision, Guid? actorId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        await MaintenanceSettlement.SettleAsync(scopes, timeProvider, cancellationToken);
        var window = await master.MaintenanceWindows.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
        if (window is null)
        {
            return Error.NotFound();
        }

        if (!window.IsOpen)
        {
            return Ended();
        }

        if (window.Revision != revision)
        {
            return Error.Concurrency();
        }

        var now = timeProvider.GetUtcNow();
        if (!window.HasBegunAt(now) && FindTooEarly(plan, now) is { } early)
        {
            return early;
        }

        return await ApplyAsync(
            window,
            () => window.Change(
                plan.Mode,
                Utc(plan.StartsAt) ?? now,
                plan.EndsAt.ToUniversalTime(),
                Utc(plan.AnnouncedFrom) ?? now,
                plan.EndsAutomatically,
                plan.MessageUk,
                plan.MessageEn,
                now,
                options.Value.LongestWindow),
            actorId,
            now,
            cancellationToken);
    }

    /// <summary>
    /// Ends the maintenance, or cancels one that has not begun.
    /// </summary>
    /// <param name="id">The window; nothing for the open one.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How it ended; 404 for an unknown window, 409 <see cref="EndedCode"/> for one that is over and when none
    /// is open.</returns>
    public async Task<Result<MaintenanceOutcome>> EndAsync(Guid? id, Guid? actorId, CancellationToken cancellationToken)
    {
        await MaintenanceSettlement.SettleAsync(scopes, timeProvider, cancellationToken);
        var window = id is { } known
            ? await master.MaintenanceWindows.FirstOrDefaultAsync(w => w.Id == known, cancellationToken)
            : await master.MaintenanceWindows.FirstOrDefaultAsync(static w => w.IsOpen, cancellationToken);
        if (window is null)
        {
            return id is null ? NoneOpen() : Error.NotFound();
        }

        if (!window.IsOpen)
        {
            return Ended();
        }

        var now = timeProvider.GetUtcNow();
        RecordStart(window, actorId, now);
        var outcome = window.End(now, actorId);
        var cancelled = outcome == MaintenanceOutcome.Cancelled;
        Record(window, cancelled ? AuditActions.MaintenanceCancelled : AuditActions.MaintenanceEnded, actorId, now);
        if (await SaveAsync(cancellationToken) is { } error)
        {
            return error;
        }

        await TellAsync(window, cancelled ? MaintenanceStep.Cancelled : MaintenanceStep.Ended, actorId);
        return outcome;
    }

    /// <summary>
    /// Moves the planned end of the open window (the operator's command).
    /// </summary>
    /// <param name="endsAt">The new planned end.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>409 <see cref="EndedCode"/> when none is open.</returns>
    public async Task<Result> MoveEndAsync(DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        await MaintenanceSettlement.SettleAsync(scopes, timeProvider, cancellationToken);
        if (await master.MaintenanceWindows.FirstOrDefaultAsync(static w => w.IsOpen, cancellationToken) is not { } window)
        {
            return NoneOpen();
        }

        var now = timeProvider.GetUtcNow();
        return await ApplyAsync(window, () => window.MoveEnd(endsAt.ToUniversalTime(), now, options.Value.LongestWindow), null, now, cancellationToken);
    }

    /// <summary>
    /// Finds the open window; it may be over by the clock already (<see cref="MaintenanceWindow.HasLapsedAt"/>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The window, not tracked, or nothing.</returns>
    public Task<MaintenanceWindow?> FindOpenAsync(CancellationToken cancellationToken)
        => master.MaintenanceWindows.AsNoTracking().FirstOrDefaultAsync(static w => w.IsOpen, cancellationToken);

    /// <summary>
    /// Converts a moment to UTC, as the database takes it.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The same moment.</returns>
    private static DateTimeOffset? Utc(DateTimeOffset? moment) => moment?.ToUniversalTime();

    /// <summary>
    /// The answer when a window is open already.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Exists() => Error.Conflict(Texts.T("Обслуговування вже заплановано або триває. Змініть чи завершіть його."), ExistsCode);

    /// <summary>
    /// The answer about a window that is over.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error Ended() => Error.Conflict(Texts.T("Це обслуговування вже завершено."), EndedCode);

    /// <summary>
    /// The answer when no window is open.
    /// </summary>
    /// <returns>The error.</returns>
    private static Error NoneOpen() => Error.Conflict(Texts.T("Зараз немає ні запланованого, ні поточного обслуговування."), EndedCode);

    /// <summary>
    /// Logs a failure of what follows a saved change.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="step">What happened to the maintenance.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Maintenance: the change ({Step}) is saved, but not everybody was told of it")]
    private static partial void LogNotTold(ILogger logger, MaintenanceStep step, Exception exception);

    /// <summary>
    /// Refuses a start further ahead than the settings allow; an announcement can then never be earlier than that before
    /// the start either.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The error, or nothing.</returns>
    private Error? FindTooEarly(MaintenancePlan plan, DateTimeOffset now)
        => plan.StartsAt is { } start && start - now > options.Value.LongestNotice
            ? Error.Validation(Texts.T("Обслуговування можна планувати не більше ніж на {0} дн. наперед.", options.Value.LongestNoticeDays))
            : null;

    /// <summary>
    /// Makes a change of the plan and saves it with its entry.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="change">The change.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="now">The moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> ApplyAsync(MaintenanceWindow window, Action change, Guid? actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            change();
        }
        catch (DomainException exception)
        {
            master.DiscardChanges();
            return Error.Validation(exception.Message);
        }

        Record(window, AuditActions.MaintenanceChanged, actorId, now);
        RecordStart(window, actorId, now);
        if (await SaveAsync(cancellationToken) is { } error)
        {
            return error;
        }

        await TellAsync(window, MaintenanceStep.Changed, actorId);
        return Result.Success();
    }

    /// <summary>
    /// Adds the entry of a change to the save that makes it.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="action">What happened.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="now">The moment.</param>
    private void Record(MaintenanceWindow window, string action, Guid? actorId, DateTimeOffset now)
    {
        if (actorId is null)
        {
            master.AuditEntries.Add(MaintenanceAudit.Entry(window, action, MaintenanceAudit.Operator, now));
        }
        else
        {
            audit.Add(action, nameof(MaintenanceWindow), window.Id.ToString(), MaintenanceAudit.Describe(window), AuditTrail.Platform);
        }
    }

    /// <summary>
    /// Notes the start of a window that has begun, once.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <param name="now">The moment.</param>
    /// <returns><see langword="true"/> when it was noted now.</returns>
    private bool RecordStart(MaintenanceWindow window, Guid? actorId, DateTimeOffset now)
    {
        if (!window.NoteStart(now))
        {
            return false;
        }

        Record(window, AuditActions.MaintenanceStarted, actorId, now);
        return true;
    }

    /// <summary>
    /// Saves a change; one that lost a race leaves nothing behind.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or nothing.</returns>
    private async Task<Error?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await master.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            Discard();
            return Error.Concurrency();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, MaintenanceWindowConfiguration.OpenIndex))
        {
            Discard();
            return Exists();
        }
    }

    /// <summary>
    /// Forgets a change that was not saved, with its entries.
    /// </summary>
    private void Discard()
    {
        audit.Discard();
        master.DiscardChanges();
    }

    /// <summary>
    /// Tells everybody of a saved change: this process and the others, the open pages, the platform's administrators. The
    /// client may be gone by now, so nothing here is cancelled with the request.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="step">What happened to it.</param>
    /// <param name="actorId">The administrator; nobody for the operator's command.</param>
    /// <returns>A task.</returns>
    private async Task TellAsync(MaintenanceWindow window, MaintenanceStep step, Guid? actorId)
    {
        await state.ChangedAsync(CancellationToken.None);
        try
        {
            // The operator's command is a process nobody is connected to: the worker's watch tells the pages.
            if (actorId is not null)
            {
                live?.SendToEveryone(LiveMethod);
            }

            using var limit = new CancellationTokenSource(actorId is null ? CommandEmailLimit : RequestEmailLimit, timeProvider);
            await OrganizationScopes.RunAsServerAsync(
                scopes,
                null,
                services => services.GetService<MaintenanceEmails>()?.SendAsync(window, step, actorId, limit.Token) ?? Task.CompletedTask);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogNotTold(logger, step, exception);
        }
    }
}
