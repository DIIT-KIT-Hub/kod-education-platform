using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// <see cref="IJobDesk"/>. A prepared file is given only when its seal opens for this job, this person and this very file,
/// the permissions of the export are still held and the rights, worked out again from the databases, are those it was made
/// with.
/// </summary>
/// <param name="services">The services of the request.</param>
/// <param name="db">The organization's database.</param>
/// <param name="master">The master database.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="user">The person.</param>
/// <param name="stepUp">Tells of a fresh confirmation.</param>
/// <param name="kinds">The kinds.</param>
/// <param name="seals">Opens the seals.</param>
/// <param name="store">The queue.</param>
/// <param name="hygiene">Deletes the files.</param>
/// <param name="schedule">Wakes the workers.</param>
/// <param name="scopes">Works the rights out again.</param>
/// <param name="files">The private files.</param>
/// <param name="audit">The audit log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class JobDesk(
    IServiceProvider services,
    OrganizationDbContext db,
    MasterDbContext master,
    OrganizationContext organization,
    ICurrentUser user,
    IStepUp stepUp,
    JobKinds kinds,
    JobSeals seals,
    JobStore store,
    JobHygiene hygiene,
    JobSchedule schedule,
    OrganizationScopes scopes,
    IFileStorage files,
    IAuditLogger audit,
    ILogger<JobDesk> logger) : IJobDesk
{
    /// <summary>
    /// The code of a file made with rights its owner no longer has as they were.
    /// </summary>
    public const string RightsChangedCode = "job_rights_changed";

    /// <summary>
    /// The code of a file that is not there: not ready, expired or deleted.
    /// </summary>
    public const string FileUnavailableCode = "job_file_unavailable";

    /// <summary>
    /// The code of a job another version of the cabinet ordered.
    /// </summary>
    public const string OutdatedCode = "job_outdated";

    /// <summary>
    /// The code of an import that cannot be confirmed: it is not checked, waits no longer or has problems.
    /// </summary>
    public const string NotConfirmableCode = "job_not_confirmable";

    /// <summary>
    /// The code of an import being saved, which can no longer be given up.
    /// </summary>
    public const string ApplyingCode = "job_applying";

    /// <summary>
    /// Gets the jobs of the person of the request.
    /// </summary>
    private IQueryable<BackgroundJob> Own
    {
        get
        {
            var userId = user.Id ?? Guid.Empty;
            return db.Set<BackgroundJob>().Where(j => j.RequestedById == userId);
        }
    }

    /// <summary>
    /// Gets those of them that ended and were not seen yet.
    /// </summary>
    private IQueryable<BackgroundJob> Unseen
        => Own.Where(static j => j.SeenAt == null && (j.State == JobState.Succeeded || j.State == JobState.Failed || j.State == JobState.AwaitingConfirmation));

    /// <inheritdoc />
    public async Task<PagedResult<JobDto>> ListAsync(JobDirection? direction, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var rows = await Own.AsNoTracking()
            .Where(j => direction == null || j.Direction == direction)
            .OrderByDescending(static j => j.CreatedAt).ThenByDescending(static j => j.Id)
            .ToPagedResultAsync(page, cancellationToken);
        var now = await store.NowAsync(cancellationToken);
        var here = organization.Require().Id;
        return new PagedResult<JobDto>([.. rows.Items.Select(j => JobMapping.ToDto(j, now, JobJson.ReadReport(seals.ReadReport(here, j))))], rows.Page, rows.PageSize, rows.TotalCount);
    }

    /// <inheritdoc />
    public async Task<Result<JobDto>> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await Own.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        return job is null ? Error.NotFound() : await DescribeAsync(job, cancellationToken);
    }

    /// <inheritdoc />
    public Task<int> CountUnseenAsync(JobDirection direction, CancellationToken cancellationToken)
        => Unseen.CountAsync(j => j.Direction == direction, cancellationToken);

    /// <inheritdoc />
    public async Task MarkSeenAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        DateTimeOffset? now = await store.NowAsync(cancellationToken);
        await Unseen.Where(j => ids.Contains(j.Id)).ExecuteUpdateAsync(s => s.SetProperty(static j => j.SeenAt, now), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<JobDto>> ConfirmAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await Own.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        if (job is null)
        {
            return Error.NotFound();
        }

        if (kinds.Find(JobDirection.Import, job.Kind) is not ImportJobKind kind || kind.Version != job.ParametersVersion)
        {
            return Outdated();
        }

        var import = kind.Create(services);
        if (!user.Has(import.Permission) || organization.Access is not (OrganizationAccess.Member or OrganizationAccess.Platform))
        {
            return Error.Forbidden();
        }

        if (import.RequiresStepUp && await stepUp.RefusalAsync(cancellationToken) is { } unconfirmed)
        {
            return unconfirmed;
        }

        var here = organization.Require().Id;
        var now = await store.NowAsync(cancellationToken);
        var report = seals.ReadReport(here, job);
        if (job.State != JobState.AwaitingConfirmation || job.ExpiresAt is not { } until || until <= now || JobJson.ReadReport(report) is not { Problems.Count: 0 })
        {
            return Error.Conflict(Texts.T("Цей імпорт не можна підтвердити: перевірка не завершена, має зауваження або файл уже видалено. Оновіть сторінку."), NotConfirmableCode);
        }

        if (seals.OpenOrder(here, job) is not { Source: { } source } order || order.UserId != user.Id)
        {
            LogForged(logger, job.Id);
            return Error.Conflict(Texts.T("Цей імпорт не можна підтвердити: перевірка не завершена, має зауваження або файл уже видалено. Оновіть сторінку."), NotConfirmableCode);
        }

        var stamp = await master.Users.AsNoTracking().Where(u => u.Id == order.UserId).Select(static u => u.SecurityStamp).FirstOrDefaultAsync(cancellationToken);
        var fingerprint = JwtTokenService.StampFingerprint(stamp);
        if (!string.Equals(fingerprint, order.Stamp, StringComparison.Ordinal))
        {
            return Error.Conflict(SignInChangedText(), RightsChangedCode);
        }

        var confirmation = new JobConfirmation(
            job.Id,
            order.UserId,
            source,
            JobSeals.HashOf(report!),
            fingerprint,
            import.RequiresStepUp,
            user.IpAddress,
            user.UserAgent,
            OdcTelemetry.CurrentTraceParent(),
            now);
        job.Confirm(seals.Seal(here, confirmation), now);
        audit.Add(AuditActions.JobImportConfirmed, nameof(BackgroundJob), job.Id.ToString(), job.Kind, AuditTrail.Organization);
        if (await SaveAsync(cancellationToken) is { } lost)
        {
            return lost;
        }

        schedule.Request(here);
        return await DescribeAsync(job, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> RemoveAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await Own.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        if (job is null)
        {
            return Error.NotFound();
        }

        if (job.IsApplying)
        {
            return Error.Conflict(Texts.T("Імпорт уже підтверджено, і його дані зберігаються: скасувати його не можна."), ApplyingCode);
        }

        var now = await store.NowAsync(cancellationToken);
        if (job.State == JobState.Running)
        {
            job.RequestCancellation(now);
        }
        else if (job.IsUnfinished)
        {
            job.Cancel(now);
        }
        else if (job.ExpiresAt is not null)
        {
            job.Expire();
        }
        else
        {
            return Result.Success();
        }

        audit.Add(AuditActions.JobCancelled, nameof(BackgroundJob), job.Id.ToString(), job.Kind, AuditTrail.Organization);
        if (await SaveAsync(cancellationToken) is { } lost)
        {
            return lost;
        }

        await hygiene.DeleteFilesAsync(job.Id, CancellationToken.None);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> OpenFileAsync(Guid id, CancellationToken cancellationToken)
    {
        var job = await Own.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, cancellationToken);
        if (job is null)
        {
            return Error.NotFound();
        }

        var here = organization.Require();
        if (job is not { State: JobState.Succeeded, ResultStorageKey: { } key } || job.ExpiresAt is not { } until || until <= await store.NowAsync(cancellationToken))
        {
            return Unavailable();
        }

        if (kinds.Find(JobDirection.Export, job.Kind) is not ReportJobKind kind)
        {
            return Outdated();
        }

        if (!kind.Allows(user))
        {
            return Error.Forbidden();
        }

        var made = seals.OpenResult(here.Id, job);
        if (made is null || made.UserId != user.Id || made.Kind != job.Kind || made.StorageKey != key || !JobFileReferences.IsOwn(key))
        {
            LogForged(logger, job.Id);
            return Unavailable();
        }

        var person = new PersonalWork(made.UserId, Languages.Current, null, SteppedUp: false, user.IpAddress, user.UserAgent);
#pragma warning disable RS0030 // The rights are worked out again as the runner did: from the databases, for the person of this very request.
        var rights = await scopes.RunAsPersonAsync(here, person, scope => scope.GetRequiredService<RightsFingerprint>().ComputeAsync(cancellationToken), cancellationToken);
#pragma warning restore RS0030
        if (!rights.IsSuccess || !string.Equals(rights.Value, made.Rights, StringComparison.Ordinal))
        {
            return Error.Conflict(Texts.T("Ваші права або вхід до облікового запису змінилися після підготовки файлу. Підготуйте його ще раз."), RightsChangedCode);
        }

        Stream content;
        try
        {
            content = await files.OpenReadAsync(key, cancellationToken);
        }
        catch (FileNotFoundException)
        {
            return Unavailable();
        }

        try
        {
            audit.Add(AuditActions.JobFileDownloaded, nameof(BackgroundJob), job.Id.ToString(), $"{job.Kind}, {job.Format}, файл {JobMapping.CodeOf(job.Id)}", AuditTrail.Organization);
            await db.SaveChangesAsync(cancellationToken);
            return new DownloadableFile(content, made.Name, made.MediaType);
        }
        catch
        {
            await content.DisposeAsync();
            throw;
        }
    }

    /// <summary>
    /// The refusal of an import ordered before the account's password or sign-ins changed.
    /// </summary>
    /// <returns>The message.</returns>
    internal static string SignInChangedText() => Texts.T("Після перевірки файлу змінився пароль або вхід до облікового запису. Передайте файл ще раз.");

    /// <summary>
    /// The refusal of a job of another version.
    /// </summary>
    /// <returns>The refusal.</returns>
    private static Error Outdated() => Error.Conflict(Texts.T("Кабінет оновлено після цього замовлення. Замовте ще раз."), OutdatedCode);

    /// <summary>
    /// The refusal of a file that is not there.
    /// </summary>
    /// <returns>The refusal.</returns>
    private static Error Unavailable() => Error.Conflict(Texts.T("Файл ще не готовий або його вже видалено. За потреби підготуйте його ще раз."), FileUnavailableCode);

    /// <summary>
    /// Logs a row whose seal does not open or names another job, person or file.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="jobId">The job.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "The seal of the background job {JobId} does not match its row: somebody changed the row in the database. Nothing was given")]
    private static partial void LogForged(ILogger logger, Guid jobId);

    /// <summary>
    /// Describes a job with its report.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job as its owner sees it.</returns>
    private async Task<JobDto> DescribeAsync(BackgroundJob job, CancellationToken cancellationToken)
        => JobMapping.ToDto(job, await store.NowAsync(cancellationToken), JobJson.ReadReport(seals.ReadReport(organization.Require().Id, job)));

    /// <summary>
    /// Saves a change of a job; a worker may have changed it at the same moment.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Conflict(Texts.T("Стан завдання щойно змінився. Оновіть сторінку та спробуйте ще раз."), "concurrency");
        }
    }
}
