using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the runner of the jobs acts as the person of a sealed order, and as nobody else

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Runs one attempt of a claimed job. The row says only which job it is: who ordered what is read from the seal and compared
/// with every field of the row, and a row that differs runs nothing. The work itself is done as the person, with the rights
/// they have now; what came of it is saved only while the lease is still this worker's.
/// </summary>
/// <param name="scopeFactory">Creates the scopes of the server's own bookkeeping.</param>
/// <param name="scopes">Runs the work as the person.</param>
/// <param name="kinds">The kinds.</param>
/// <param name="seals">Opens the seals.</param>
/// <param name="options">The settings.</param>
/// <param name="pause">Tells of a maintenance.</param>
/// <param name="time">The clock of the renewals; what is saved is of the database's.</param>
/// <param name="logger">The logger.</param>
/// <param name="metrics">The metrics.</param>
/// <param name="live">Tells the open pages of the owner.</param>
internal sealed partial class JobRunner(
    IServiceScopeFactory scopeFactory,
    OrganizationScopes scopes,
    JobKinds kinds,
    JobSeals seals,
    IOptions<JobOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<JobRunner> logger,
    OdcMetrics? metrics = null,
    ILiveMessages? live = null)
{
    /// <summary>
    /// What the open pages of the owner are told: the job changed, ask for it again.
    /// </summary>
    public const string ChangedMessage = "JobChanged";

    /// <summary>
    /// How often the lease is renewed.
    /// </summary>
    private static readonly TimeSpan Renewal = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long the end of an attempt may take to be saved, also while the worker stops.
    /// </summary>
    private static readonly TimeSpan SettleLimit = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long one query of a job may take: a little longer than the two minutes the databases let their application roles
    /// (nobody waits for the answer), so it is always the database that ends a slow one and says why (review R16-04).
    /// </summary>
    private static readonly TimeSpan QueryLimit = TimeSpan.FromMinutes(2) + TimeSpan.FromSeconds(15);

    /// <summary>
    /// The attempt is not this worker's any more: nothing is saved.
    /// </summary>
    private static readonly Ending Lost = new("lost");

    /// <summary>
    /// The attempt is given back without counting.
    /// </summary>
    private static readonly Ending Released = new("released");

    /// <summary>
    /// The export is a long one: it goes over to the lane of such ones, so nobody's short one waits for it.
    /// </summary>
    private static readonly Ending Moved = new("moved") { Change = static (job, now) => job.MoveToLargeLane(now) };

    /// <summary>
    /// The end is saved already: the owner gave the job up while its file was being prepared.
    /// </summary>
    private static readonly Ending GivenUp = new("cancelled");

    /// <summary>
    /// The end is saved already, with the file.
    /// </summary>
    private static readonly Ending Saved = new("succeeded");

    /// <summary>
    /// Runs one attempt of a job and saves its end.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The claimed job.</param>
    /// <param name="stopping">The stop of the worker.</param>
    /// <returns>A task.</returns>
    public async Task RunAsync(Organization organization, BackgroundJob job, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(job);
        var token = job.LeaseToken ?? throw new InvalidOperationException("Only a claimed job is run.");
        var culture = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.Normalize(job.Language) ?? Languages.Ukrainian));
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        var order = seals.OpenOrder(organization.Id, job);
        var confirmation = job.ConfirmedAt is null ? null : seals.OpenConfirmation(organization.Id, job);
        using var activity = Begin(job, confirmation?.TraceParent ?? order?.TraceParent);
        using var attempt = new JobAttempt(options.Value.MaxDuration, time, stopping);
        using var ended = new CancellationTokenSource();
        var renewals = RenewAsync(organization, job.Id, token, attempt, ended.Token);
        try
        {
            var ending = await WorkAsync(organization, job, token, order, confirmation, attempt);
            await SettleAsync(organization, job, token, ending);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // The end could not be saved: the lease runs out and the job is taken again.
            LogUnsettled(logger, job.Id, exception);
            OdcTelemetry.Fail(activity, exception.GetType().Name);
        }
        finally
        {
            await ended.CancelAsync();
            await renewals;
        }
    }

    /// <summary>
    /// Goes on with the trace of the request that ordered or confirmed the job, so the audit entries of the job carry it.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="traceParent">The trace.</param>
    /// <returns>The span.</returns>
    private static Activity Begin(BackgroundJob job, string? traceParent)
    {
        var name = $"job {job.Kind}";
        var activity = ActivityContext.TryParse(traceParent, null, isRemote: true, out var parent)
            ? OdcTelemetry.Source.StartActivity(name, ActivityKind.Consumer, parent)
            : OdcTelemetry.Source.StartActivity(name, ActivityKind.Consumer);
        if (activity is null)
        {
            // Nobody listens: the identifiers of the trace are needed all the same.
            activity = new Activity(name);
            if (traceParent is not null)
            {
                activity.SetParentId(traceParent);
            }

            activity.Start();
        }

        activity.SetTag("odc.job.kind", job.Kind);
        activity.SetTag("odc.job.direction", job.Direction.ToString());
        activity.SetTag("odc.job.attempt", job.Attempts);
        return activity;
    }

    /// <summary>
    /// The end of a job that cannot be done.
    /// </summary>
    /// <param name="message">Why, for the person.</param>
    /// <returns>The end.</returns>
    private static Ending Failure(string message) => new("failed") { Change = (job, now) => job.Fail(message, now), Outcome = JobOutcome.Failed };

    /// <summary>
    /// The message of a failure the person can do nothing about.
    /// </summary>
    /// <returns>The message.</returns>
    private static string BrokenText() => Texts.T("Не вдалося виконати через помилку в кабінеті. Спробуйте ще раз. Якщо помилка повториться, зверніться до адміністратора.");

    /// <summary>
    /// The message of a job whose query takes too long.
    /// </summary>
    /// <returns>The message.</returns>
    private static string SlowText() => Texts.T("Виконання тривало задовго. Звузьте відбір або розділіть файл на частини.");

    /// <summary>
    /// The message of a job nobody could do for a day.
    /// </summary>
    /// <returns>The message.</returns>
    private static string WaitedText() => Texts.T("Потрібна служба не відповідала протягом доби. Замовте ще раз.");

    /// <summary>
    /// The message of a job whose turn did not come for a day: no service refused it, the queue stood (review R16-07).
    /// </summary>
    /// <returns>The message.</returns>
    private static string QueuedText() => Texts.T("Завдання не дочекалося своєї черги протягом доби. Замовте його ще раз.");

    /// <summary>
    /// The message of a job ordered by another version.
    /// </summary>
    /// <returns>The message.</returns>
    private static string OutdatedText() => Texts.T("Кабінет оновлено після цього замовлення. Замовте ще раз.");

    /// <summary>
    /// The end of an attempt that failed: tried again, unless it was the last one or the job is too old.
    /// </summary>
    /// <param name="counts">Whether the attempt counts.</param>
    /// <param name="asked">How long the service asked to wait.</param>
    /// <param name="given">What the person is told when it was the last attempt.</param>
    /// <returns>The end.</returns>
    private static Ending Again(bool counts, TimeSpan? asked = null, string? given = null) => new("retried")
    {
        Change = (job, now) =>
        {
            if (now - (job.ConfirmedAt ?? job.CreatedAt) > BackgroundJob.Lifetime)
            {
                job.Fail(WaitedText(), now);
            }
            else if (counts && job.Attempts >= BackgroundJob.MaxAttempts)
            {
                job.Fail(given ?? BrokenText(), now);
            }
            else
            {
                job.TryAgain(now + (counts ? JobFailures.PauseAfter(job.Attempts) : JobFailures.WaitAfter(job.Postponed, asked)), counts);
            }
        },
        Outcome = JobOutcome.Failed,
    };

    /// <summary>
    /// The end a refusal leads to: a service that is busy is asked again, everything else is final.
    /// </summary>
    /// <param name="error">The refusal.</param>
    /// <returns>The end.</returns>
    private static Ending Refused(Error error) => JobFailures.IsPassing(error) ? Again(counts: false, error.RetryAfter) : Failure(error.Message);

    /// <summary>
    /// Whether the order is of this very job, and of this order of it: a former row written back after the job ended names the
    /// moment it was made.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="order">The order.</param>
    /// <param name="parameters">The parameters as they read.</param>
    /// <returns>Whether every field is the same.</returns>
    private static bool IsOf(Organization organization, BackgroundJob job, JobOrder order, string parameters)
        => order.JobId == job.Id
            && order.OrganizationId == organization.Id
            && order.UserId == job.RequestedById
            && order.Direction == job.Direction
            && order.Version == job.ParametersVersion
            && order.OrderedAt == job.CreatedAt
            && string.Equals(order.Kind, job.Kind, StringComparison.Ordinal)
            && string.Equals(order.Format, job.Format, StringComparison.Ordinal)
            && string.Equals(order.Source, job.SourceSha256, StringComparison.Ordinal)
            && string.Equals(order.Parameters, JobSeals.HashOf(parameters), StringComparison.Ordinal);

    /// <summary>
    /// Lets the queries of a job take as long as the databases allow: nobody waits for the answer.
    /// </summary>
    /// <param name="services">The services of the person's scope.</param>
    private static void LetQueriesTakeLonger(IServiceProvider services)
    {
        services.GetRequiredService<OrganizationDbContext>().Database.SetCommandTimeout(QueryLimit);
        services.GetRequiredService<MasterDbContext>().Database.SetCommandTimeout(QueryLimit);
    }

    /// <summary>
    /// Whether a job was ordered, or its import confirmed, longer ago than a job is tried (review R12-F07): a row copied back
    /// from an earlier day does nothing more. The moment is of the database's clock: that of the claim.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <returns>Whether it is too old.</returns>
    private static bool IsOver(BackgroundJob job) => job.LeasedUntil - JobStore.Lease - (job.ConfirmedAt ?? job.CreatedAt) > BackgroundJob.Lifetime;

    /// <summary>
    /// Logs a row that does not match its seal.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="code">The organization's code.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The row of the background job {JobId} of the organization {Code} does not match its sealed order: somebody wrote it in the database. Nothing was run")]
    private static partial void LogForged(ILogger logger, Guid jobId, string code);

    /// <summary>
    /// Logs an attempt that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="attempt">Which attempt it was.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The background job {JobId} ({Kind}) failed at its attempt {Attempt}")]
    private static partial void LogFailed(ILogger logger, string kind, Guid jobId, int attempt, Exception exception);

    /// <summary>
    /// Logs an attempt put off.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="reason">The type of the failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The background job {JobId} ({Kind}) waits for a service that does not answer ({Reason})")]
    private static partial void LogPutOff(ILogger logger, string kind, Guid jobId, string reason);

    /// <summary>
    /// Logs the end of an attempt.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="outcome">What became of it.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The background job {JobId} ({Kind}): {Outcome}")]
    private static partial void LogEnded(ILogger logger, string kind, Guid jobId, string outcome);

    /// <summary>
    /// Logs an end that could not be saved.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The end of an attempt of the background job {JobId} was not saved; it is taken again when its lease runs out")]
    private static partial void LogUnsettled(ILogger logger, Guid jobId, Exception exception);

    /// <summary>
    /// Logs a file that could not be deleted now.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The files of the background job {JobId} were not deleted; a later round deletes them")]
    private static partial void LogUndeleted(ILogger logger, Guid jobId, Exception exception);

    /// <summary>
    /// Renews the lease until the attempt ends, and breaks the work off when the owner gave the job up, the lease was lost
    /// or a maintenance began.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="attempt">The attempt.</param>
    /// <param name="ended">Cancelled once the attempt ended.</param>
    /// <returns>A task.</returns>
    private async Task RenewAsync(Organization organization, Guid jobId, Guid token, JobAttempt attempt, CancellationToken ended)
    {
        var renewed = time.GetTimestamp();
        using var timer = new PeriodicTimer(Renewal, time);
        try
        {
            while (await timer.WaitForNextTickAsync(ended))
            {
                if (pause.IsOn)
                {
                    attempt.Interrupt(JobInterruption.Released);
                    continue;
                }

                var (isDone, lease) = await scopes.TryRunAsync(organization, services => services.GetRequiredService<JobStore>().RenewAsync(jobId, token, ended), ended);
                if (isDone && lease == JobLease.Held)
                {
                    renewed = time.GetTimestamp();
                }
                else if (isDone)
                {
                    attempt.Interrupt(lease == JobLease.Lost ? JobInterruption.Lost : JobInterruption.CancelRequested);
                }
                else if (time.GetElapsedTime(renewed) > JobStore.Lease - Renewal)
                {
                    // The database has not answered for so long that another worker may take the job.
                    attempt.Interrupt(JobInterruption.Lost);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The attempt ended.
        }
    }

    /// <summary>
    /// Does the work and turns every failure into an end.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="order">The opened order.</param>
    /// <param name="confirmation">The opened confirmation.</param>
    /// <param name="attempt">The attempt.</param>
    /// <returns>The end.</returns>
    private async Task<Ending> WorkAsync(Organization organization, BackgroundJob job, Guid token, JobOrder? order, JobConfirmation? confirmation, JobAttempt attempt)
    {
        try
        {
            return await ChooseAsync(organization, job, token, order, confirmation, attempt);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && attempt.Interruption != JobInterruption.None)
        {
            return attempt.Interruption switch
            {
                JobInterruption.Released => Released,
                JobInterruption.TimedOut => Failure(SlowText()),
                JobInterruption.CancelRequested => new Ending("cancelled") { Change = static (cancelled, now) => cancelled.Cancel(now) },
                _ => Lost,
            };
        }
        catch (DomainException exception)
        {
            return Failure(exception.Message);
        }
        catch (JsonException exception)
        {
            LogFailed(logger, job.Kind, job.Id, job.Attempts, exception);
            return Failure(OutdatedText());
        }
        catch (Exception exception) when (JobFailures.IsPassing(exception))
        {
            LogPutOff(logger, job.Kind, job.Id, exception.GetType().Name);
            return Again(counts: false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogFailed(logger, job.Kind, job.Id, job.Attempts, exception);
            return Again(counts: true, given: JobFailures.TimedOut(exception) ? SlowText() : null);
        }
    }

    /// <summary>
    /// Checks the row against the seals and runs what was ordered.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="order">The opened order.</param>
    /// <param name="confirmation">The opened confirmation.</param>
    /// <param name="attempt">The attempt.</param>
    /// <returns>The end.</returns>
    private async Task<Ending> ChooseAsync(Organization organization, BackgroundJob job, Guid token, JobOrder? order, JobConfirmation? confirmation, JobAttempt attempt)
    {
        if (kinds.Find(job.Direction, job.Kind) is not { } kind)
        {
            // Its lease ran out in the hands of a worker of a newer version: one of that version takes it again.
            return Released;
        }

        var parameters = seals.ReadParameters(organization.Id, job);
        if (order is null || parameters is null || !IsOf(organization, job, order, parameters) || (job.ConfirmedAt is not null && !IsConfirmed(organization, job, order, confirmation)))
        {
            return Forged(organization, job);
        }

        if (job.IsGivenUp)
        {
            return new Ending("cancelled") { Change = static (cancelled, now) => cancelled.Cancel(now) };
        }

        if (IsOver(job))
        {
            // The claim counted this attempt; one put off before waited for a service.
            return Failure(job.Attempts <= 1 && job.Postponed == 0 ? QueuedText() : WaitedText());
        }

        if (confirmation is not null && !string.Equals(confirmation.Stamp, order.Stamp, StringComparison.Ordinal))
        {
            return Failure(JobDesk.SignInChangedText());
        }

        if (kind.Version != order.Version)
        {
            return Failure(OutdatedText());
        }

        if (job.Attempts > BackgroundJob.MaxAttempts)
        {
            // Its workers died one after another: whatever it is, it is not tried once more.
            return Failure(BrokenText());
        }

        return kind switch
        {
            ReportJobKind report => await ExportAsync(organization, job, token, report, order, parameters, attempt),
            ImportJobKind import => await ImportAsync(organization, job, import, order, confirmation, JobJson.Read<Dictionary<string, string>>(parameters), attempt),
            _ => throw new UnreachableException(),
        };
    }

    /// <summary>
    /// Whether the confirmation is of this very import: the file ordered, the report shown, by its owner.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="order">The order.</param>
    /// <param name="confirmation">The confirmation.</param>
    /// <returns>Whether it is.</returns>
    private bool IsConfirmed(Organization organization, BackgroundJob job, JobOrder order, JobConfirmation? confirmation)
        => confirmation is not null
            && confirmation.JobId == job.Id
            && confirmation.UserId == order.UserId
            && confirmation.ConfirmedAt == job.ConfirmedAt
            && string.Equals(confirmation.Source, order.Source, StringComparison.Ordinal)
            && seals.ReadReport(organization.Id, job) is { } report
            && string.Equals(confirmation.Report, JobSeals.HashOf(report), StringComparison.Ordinal);

    /// <summary>
    /// Ends a job nobody ordered as it stands, and tells the operator.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <returns>The end.</returns>
    private Ending Forged(Organization organization, BackgroundJob job)
    {
        LogForged(logger, job.Id, organization.Code);
        return Failure(BrokenText());
    }

    /// <summary>
    /// Prepares the file of an export: the query is sent as the person and the file stored; then, in a scope whose rights
    /// are read anew, the end is saved only when the rights are still those the file was made with.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="order">The order.</param>
    /// <param name="parameters">The query as it was kept.</param>
    /// <param name="attempt">The attempt.</param>
    /// <returns>The end.</returns>
    private async Task<Ending> ExportAsync(Organization organization, BackgroundJob job, Guid token, ReportJobKind kind, JobOrder order, string parameters, JobAttempt attempt)
    {
        var person = new PersonalWork(order.UserId, job.Language, order.Stamp, order.SteppedUp, order.IpAddress, order.UserAgent);
        StoredBlob? stored = null;
        Guid? reservation = null;
        var isKept = false;
        try
        {
            var made = await scopes.RunAsPersonAsync<Result<MadeFile>>(
                organization,
                person,
                async services =>
                {
                    LetQueriesTakeLonger(services);
                    if (job.Lane == JobLane.LargeExports)
                    {
                        services.GetRequiredService<ReportLimits>().UseLargeLane();
                    }

                    var rights = await services.GetRequiredService<RightsFingerprint>().ComputeAsync(attempt.Token);
                    var result = await kind.RunAsync(services, parameters, attempt.Token);
                    if (!result.IsSuccess)
                    {
                        return result.Error;
                    }

                    await using var content = result.Value.Content;
                    if (content.CanSeek && !services.GetRequiredService<IStorageSpace>().HasRoomFor(content.Length))
                    {
                        return new Error("storage_low", Texts.T("На сервері закінчується місце для файлів. Спробуйте пізніше."), ErrorType.Unavailable);
                    }

                    // How large the file is was not known when it was ordered (review R12-F01): the room is held until the row
                    // names the file, so exports ordered while there was some left do not pass the quota together.
                    var room = await services.GetRequiredService<StorageQuota>().ReserveAsync(
                        services.GetRequiredService<OrganizationDbContext>(),
                        services.GetRequiredService<JobOrders>().Kept,
                        order.UserId,
                        content.Length,
                        attempt.Token);
                    if (!room.IsSuccess)
                    {
                        return room.Error;
                    }

                    reservation = room.Value.Reservation;
                    stored = await services.GetRequiredService<IFileStorage>().SaveAsync(content, JobFileReferences.StorageCategory, options.Value.MaxResultMegabytes * 1024L * 1024, attempt.Token);
                    return new MadeFile(stored, result.Value.FileName, result.Value.ContentType, rights);
                },
                attempt.Token);
            var file = made.IsSuccess ? made.Value : made.Error;
            if (!file.IsSuccess)
            {
                return job.Lane == JobLane.Exports && file.Error.Code == ReportLimits.TooLargeCode ? Moved : Refused(file.Error);
            }

            var saved = await scopes.RunAsPersonAsync(
                organization,
                person,
                async services =>
                {
                    var rights = await services.GetRequiredService<RightsFingerprint>().ComputeAsync(attempt.Token);
                    if (!string.Equals(rights, file.Value.Rights, StringComparison.Ordinal))
                    {
                        return Failure(Texts.T("Ваші права змінилися, поки готували файл. Підготуйте його ще раз."));
                    }

                    // From here on a failure does not tell whether the row names the file: one it does not name is swept away.
                    isKept = true;
                    var ending = await SavePreparedAsync(services, organization, job, token, file.Value);
                    isKept = ReferenceEquals(ending, Saved);
                    return ending;
                },
                attempt.Token);
            return saved.IsSuccess ? saved.Value : Refused(saved.Error);
        }
        finally
        {
            if (stored is not null && !isKept)
            {
                await DiscardAsync(organization, job.Id, stored.StorageKey);
            }

            if (reservation is { } held)
            {
                await GiveBackAsync(organization, held);
            }
        }
    }

    /// <summary>
    /// Saves the end of an export with its file and its audit entry, as the person.
    /// </summary>
    /// <param name="services">The services of the person's scope.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="file">The file.</param>
    /// <returns>Whether it was saved, given up by its owner meanwhile or no longer this worker's.</returns>
    private async Task<Ending> SavePreparedAsync(IServiceProvider services, Organization organization, BackgroundJob job, Guid token, MadeFile file)
    {
        using var limit = new CancellationTokenSource(SettleLimit);
        var audit = services.GetRequiredService<IAuditLogger>();
        var seal = seals.Seal(organization.Id, new PreparedFile(job.Id, job.RequestedById, job.Kind, file.Blob.StorageKey, file.Blob.Sha256, file.Name, file.MediaType, file.Rights));
        var ending = Saved;
        var isSaved = await services.GetRequiredService<JobStore>().SettleAsync(
            job.Id,
            token,
            (ended, now) =>
            {
                // The owner may have given it up after the last renewal of the lease.
                ending = ended.IsGivenUp ? GivenUp : Saved;
                if (ended.IsGivenUp)
                {
                    ended.Cancel(now);
                    return;
                }

                audit.Add(AuditActions.JobFilePrepared, nameof(BackgroundJob), ended.Id.ToString(), $"{ended.Kind}, {ended.Format}, файл {JobMapping.CodeOf(ended.Id)}", AuditTrail.Organization);
                ended.Prepared(file.Blob, file.Name, file.MediaType, seal, now, now.AddHours(options.Value.ResultHours));
                Announce(ended, now, JobOutcome.Succeeded);
            },
            limit.Token);
        if (!isSaved)
        {
            return Lost;
        }

        await services.GetRequiredService<DomainEventDispatcher>().DeliverRaisedAsync(limit.Token);
        return ending;
    }

    /// <summary>
    /// Checks the file of an import, or saves what it holds once its owner confirmed it.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="order">The order.</param>
    /// <param name="confirmation">The confirmation, when the import is to be saved.</param>
    /// <param name="choices">The choices made beside the file.</param>
    /// <param name="attempt">The attempt.</param>
    /// <returns>The end.</returns>
    private async Task<Ending> ImportAsync(
        Organization organization,
        BackgroundJob job,
        ImportJobKind kind,
        JobOrder order,
        JobConfirmation? confirmation,
        Dictionary<string, string> choices,
        JobAttempt attempt)
    {
        var applies = confirmation is not null;
        var person = confirmation is null
            ? new PersonalWork(order.UserId, job.Language, order.Stamp, order.SteppedUp, order.IpAddress, order.UserAgent)
            : new PersonalWork(order.UserId, job.Language, confirmation.Stamp, confirmation.SteppedUp, confirmation.IpAddress, confirmation.UserAgent);
        var isForged = false;
        var ran = await scopes.RunAsPersonAsync<Result<ImportOutcome>>(
            organization,
            person,
            async services =>
            {
                LetQueriesTakeLonger(services);
                var import = kind.Create(services);
                if (!services.GetRequiredService<ICurrentUser>().Has(import.Permission))
                {
                    return Error.Forbidden();
                }

                if (!JobFileReferences.IsOwn(job.SourceStorageKey))
                {
                    isForged = true;
                    return Error.NotFound();
                }

                await using var content = await services.GetRequiredService<IFileStorage>().OpenReadAsync(job.SourceStorageKey!, attempt.Token);
                if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(content, attempt.Token)), order.Source, StringComparison.Ordinal))
                {
                    isForged = true;
                    return Error.NotFound();
                }

                content.Position = 0;
                return await import.RunAsync(new ImportInput(content, job.SourceName!, content.Length, choices), applies, attempt.Token);
            },
            attempt.Token);
        if (isForged)
        {
            return Forged(organization, job);
        }

        var outcome = ran.IsSuccess ? ran.Value : ran.Error;
        if (!outcome.IsSuccess)
        {
            return Refused(outcome.Error);
        }

        if (applies && (outcome.Value.Applied || outcome.Value.Problems.Count == 0))
        {
            // It is saved: whatever happened to the account meanwhile, the job says what was done.
            var report = seals.ProtectReport(organization.Id, job.Id, JobJson.WriteReport(outcome.Value));
            return new Ending("succeeded")
            {
                Change = (ended, now) => ended.Applied(report, outcome.Value.Problems.Count, now, now.AddHours(options.Value.ResultHours)),
                Outcome = JobOutcome.Succeeded,
            };
        }

        // A password changed or an account blocked during the check ends the import instead of offering it.
        var stands = await scopes.RunAsPersonAsync(organization, person, static _ => Task.FromResult(true), attempt.Token);
        if (!stands.IsSuccess)
        {
            return Refused(stands.Error);
        }

        var shown = seals.ProtectReport(organization.Id, job.Id, JobJson.WriteReport(outcome.Value));
        return new Ending("checked")
        {
            Change = (ended, now) => ended.Checked(shown, outcome.Value.Problems.Count, now, now.AddHours(options.Value.SourceHours)),
            Outcome = JobOutcome.AwaitingConfirmation,
        };
    }

    /// <summary>
    /// Saves the end of an attempt as the server, tells the other modules and the owner's open pages, and deletes what the
    /// job no longer needs.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="job">The job.</param>
    /// <param name="token">The lease.</param>
    /// <param name="ending">The end.</param>
    /// <returns>A task.</returns>
    private async Task SettleAsync(Organization organization, BackgroundJob job, Guid token, Ending ending)
    {
        using var limit = new CancellationTokenSource(SettleLimit);
        var name = ending.Name;
        if (ReferenceEquals(ending, Released))
        {
            await OrganizationScopes.RunAsServerAsync(scopeFactory, organization, services => services.GetRequiredService<JobStore>().ReleaseAsync(job.Id, token, limit.Token));
        }
        else if (ending.Change is { } change)
        {
            await OrganizationScopes.RunAsServerAsync(scopeFactory, organization, async services =>
            {
                var isSaved = await services.GetRequiredService<JobStore>().SettleAsync(
                    job.Id,
                    token,
                    (ended, now) =>
                    {
                        if (ended.IsGivenUp)
                        {
                            // Also when it was given up after the last renewal of the lease.
                            ended.Cancel(now);
                            name = GivenUp.Name;
                            return;
                        }

                        change(ended, now);
                        if (ended.State == JobState.Failed)
                        {
                            name = "failed";
                        }

                        if (ending.Outcome is { } outcome && ended.State != JobState.Queued)
                        {
                            Announce(ended, now, outcome);
                        }
                    },
                    limit.Token);
                if (!isSaved)
                {
                    name = Lost.Name;
                    return;
                }

                await services.GetRequiredService<DomainEventDispatcher>().DeliverRaisedAsync(limit.Token);
                await DeleteFilesAsync(services, job.Id, limit.Token);
            });
        }

        metrics?.RecordJob(job.Direction == JobDirection.Export ? "export" : "import", name);
        LogEnded(logger, job.Kind, job.Id, name);
        live?.Send([job.RequestedById], ChangedMessage, job.Id);
    }

    /// <summary>
    /// Tells the other modules of the end of a job nobody watches any more.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="now">The moment.</param>
    /// <param name="outcome">The outcome.</param>
    private void Announce(BackgroundJob job, DateTimeOffset now, JobOutcome outcome)
    {
        if (now - (job.ConfirmedAt ?? job.CreatedAt) > options.Value.NoticeAfter)
        {
            job.Announce(outcome);
        }
    }

    /// <summary>
    /// Deletes the files an ended job no longer needs.
    /// </summary>
    /// <param name="services">The services of the server's scope.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task DeleteFilesAsync(IServiceProvider services, Guid jobId, CancellationToken cancellationToken)
    {
        try
        {
            await services.GetRequiredService<JobHygiene>().DeleteFilesAsync(jobId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogUndeleted(logger, jobId, exception);
        }
    }

    /// <summary>
    /// Deletes a file that was stored for nothing.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="storageKey">The file.</param>
    /// <returns>A task.</returns>
    private async Task DiscardAsync(Organization organization, Guid jobId, string storageKey)
    {
        try
        {
            await OrganizationScopes.RunAsServerAsync(scopeFactory, organization, services => services.GetRequiredService<IFileStorage>().DeleteAsync(storageKey, CancellationToken.None));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogUndeleted(logger, jobId, exception);
        }
    }

    /// <summary>
    /// Gives the room of a file back: its row counts from now on, or there is no file.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="reservation">The reservation.</param>
    /// <returns>A task.</returns>
    private async Task GiveBackAsync(Organization organization, Guid reservation)
        => await scopes.TryRunAsync(
            organization,
            async services =>
            {
                await new StorageLease(services.GetRequiredService<OrganizationDbContext>(), reservation).DisposeAsync();
                return true;
            },
            CancellationToken.None);

    /// <summary>
    /// How an attempt ended.
    /// </summary>
    /// <param name="Name">What the metric calls it.</param>
    private sealed record Ending(string Name)
    {
        /// <summary>
        /// Gets what is saved, at the moment of the database.
        /// </summary>
        public Action<BackgroundJob, DateTimeOffset>? Change { get; init; }

        /// <summary>
        /// Gets what the other modules are told when the job ended with it.
        /// </summary>
        public JobOutcome? Outcome { get; init; }
    }

    /// <summary>
    /// A file made and stored, with the rights it was made with.
    /// </summary>
    /// <param name="Blob">The stored file.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="MediaType">Its media type.</param>
    /// <param name="Rights">The fingerprint of the rights.</param>
    private sealed record MadeFile(StoredBlob Blob, string Name, string MediaType, string Rights);
}
