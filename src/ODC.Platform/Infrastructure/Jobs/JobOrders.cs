using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Configurations;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Writes the orders: the row with its seal, within the limits of a person and of the organization, once per request.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="master">The master database (the security stamp of the account).</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="user">The person.</param>
/// <param name="seals">Seals the orders.</param>
/// <param name="store">The queue.</param>
/// <param name="schedule">Wakes the workers.</param>
/// <param name="quota">The room the files of the jobs may take.</param>
/// <param name="audit">The audit log.</param>
/// <param name="options">The settings.</param>
internal sealed class JobOrders(
    OrganizationDbContext db,
    MasterDbContext master,
    OrganizationContext organization,
    ICurrentUser user,
    JobSeals seals,
    JobStore store,
    JobSchedule schedule,
    StorageQuota quota,
    IAuditLogger audit,
    IOptions<JobOptions> options)
{
    /// <summary>
    /// The code of the refusal of one job too many.
    /// </summary>
    public const string LimitCode = "job_limit";

    /// <summary>
    /// The code of the refusal of a request key that belongs to another request.
    /// </summary>
    public const string RequestKeyCode = "idempotency_key";

    /// <summary>
    /// The name of the lock the unfinished jobs are counted under.
    /// </summary>
    private const string LimitLock = "background-jobs";

    /// <summary>
    /// The bytes the files of a job take.
    /// </summary>
    private static readonly Expression<Func<BackgroundJob, long?>> SizeOf = static j
        => (j.SourceStorageKey == null ? 0 : j.SourceSize ?? 0) + (j.ResultStorageKey == null ? 0 : j.ResultSize ?? 0);

    /// <summary>
    /// Gets how much the files of the jobs take: the given ones and the prepared ones.
    /// </summary>
    public StoredSizes Kept => new(
        StorageArea.Jobs,
        async (owner, token) => await db.Set<BackgroundJob>().Where(j => j.RequestedById == owner).SumAsync(SizeOf, token) ?? 0,
        async token => await db.Set<BackgroundJob>().SumAsync(SizeOf, token) ?? 0);

    /// <summary>
    /// Gets a value indicating whether the person of the request may order anything here: they work in the organization or
    /// administer the platform. A guest orders nothing: they see single documents, not registers.
    /// </summary>
    public bool CanOrder => user is { IsAuthenticated: true, Id: not null } && organization is { Current: not null, Access: OrganizationAccess.Member or OrganizationAccess.Platform };

    /// <summary>
    /// What a request asks for, to be compared with an earlier one of the same key.
    /// </summary>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="format">The format of an export.</param>
    /// <param name="fileName">The name of the given file.</param>
    /// <param name="fileSize">Its size.</param>
    /// <returns>The text.</returns>
    public static string RequestOf(string parameters, string? format, string? fileName = null, long? fileSize = null)
        => string.Create(CultureInfo.InvariantCulture, $"{parameters}\n{format}\n{fileName}\n{fileSize}");

    /// <summary>
    /// Finds what the same request ordered before.
    /// </summary>
    /// <param name="kind">The kind asked for now.</param>
    /// <param name="requestKey">The key of the request, if it has one.</param>
    /// <param name="request">What it asks for (<see cref="RequestOf"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, nothing, or the refusal of a key used for another request.</returns>
    public async Task<Result<BackgroundJob?>> FindRepeatedAsync(JobKind kind, Guid? requestKey, string request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (requestKey is null)
        {
            return Result<BackgroundJob?>.Success(null);
        }

        var userId = user.Id;
        var job = await db.Set<BackgroundJob>().AsNoTracking().FirstOrDefaultAsync(j => j.RequestedById == userId && j.RequestKey == requestKey, cancellationToken);
        return job is null || (job.Direction == kind.Direction && string.Equals(job.Kind, kind.Name, StringComparison.Ordinal) && seals.IsRequestOf(organization.Require().Id, job, request))
            ? Result<BackgroundJob?>.Success(job)
            : Error.Conflict(Texts.T("Цей запит уже використано для іншого завдання. Оновіть сторінку та спробуйте ще раз."), RequestKeyCode);
    }

    /// <summary>
    /// Refuses one unfinished job too many, before anything is done for it; <see cref="AddAsync"/> counts again.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckLimitsAsync(CancellationToken cancellationToken)
    {
        var userId = user.Id;
        var unfinished = db.Set<BackgroundJob>().Where(static j => j.State == JobState.Queued || j.State == JobState.Running || j.State == JobState.AwaitingConfirmation);
        if (await unfinished.CountAsync(j => j.RequestedById == userId, cancellationToken) >= options.Value.UnfinishedPerPerson)
        {
            return Error.Conflict(Texts.T("Одночасно можна мати не більше {0} незавершених завдань імпорту й експорту. Дочекайтеся завершення або скасуйте одне з них.", options.Value.UnfinishedPerPerson), LimitCode);
        }

        return await unfinished.CountAsync(cancellationToken) >= options.Value.UnfinishedPerOrganization
            ? Error.Conflict(Texts.T("В організації зараз забагато незавершених завдань імпорту й експорту. Спробуйте трохи пізніше."), LimitCode)
            : null;
    }

    /// <summary>
    /// Orders a job and wakes a worker once it is saved.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="format">The format of an export.</param>
    /// <param name="source">The stored file of an import with its name.</param>
    /// <param name="steppedUp">Whether the person just confirmed with the second factor.</param>
    /// <param name="requestKey">The key of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job — the earlier one when the request was repeated, or the very same export still waits —, or the refusal.</returns>
    public async Task<Result<BackgroundJob>> AddAsync(
        JobKind kind,
        string parameters,
        string? format,
        (StoredBlob Blob, string Name)? source,
        bool steppedUp,
        Guid? requestKey,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(parameters);
        var userId = user.Id;
        if (!CanOrder || userId is not { } person)
        {
            return Error.Forbidden();
        }

        var here = organization.Require();
        var stamp = await master.Users.AsNoTracking().Where(u => u.Id == person).Select(static u => u.SecurityStamp).FirstOrDefaultAsync(cancellationToken);
        Task<Result<BackgroundJob>> OrderAsync(CancellationToken token) => InsertAsync(here.Id, person, stamp, kind, parameters, format, source, steppedUp, requestKey, token);
        Result<BackgroundJob> ordered;
        try
        {
            ordered = await ModelRules.InTransactionAsync(
                db,
                OrderAsync,
                async (order, ct) => order.IsSuccess && await db.Set<BackgroundJob>().AnyAsync(j => j.Id == order.Value.Id, ct),
                cancellationToken);
        }
        catch (DbUpdateException exception) when (requestKey is not null && DatabaseErrors.IsUniqueViolation(exception, BackgroundJobConfiguration.RequestIndex))
        {
            db.DiscardChanges();
            audit.Discard();
            var earlier = await FindRepeatedAsync(kind, requestKey, RequestOf(parameters, format, source?.Name, source?.Blob.Size), cancellationToken);
            if (!earlier.IsSuccess)
            {
                return earlier.Error;
            }

            return earlier.Value is { } first ? first : Error.Duplicate();
        }

        if (ordered.IsSuccess)
        {
            schedule.Request(here.Id);
        }

        return ordered;
    }

    /// <summary>
    /// Inserts an order in its transaction.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="person">The person.</param>
    /// <param name="stamp">The security stamp of the account.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="format">The format of an export.</param>
    /// <param name="source">The stored file of an import with its name.</param>
    /// <param name="steppedUp">Whether the person just confirmed with the second factor.</param>
    /// <param name="requestKey">The key of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or the refusal.</returns>
    private async Task<Result<BackgroundJob>> InsertAsync(
        Guid organizationId,
        Guid person,
        string? stamp,
        JobKind kind,
        string parameters,
        string? format,
        (StoredBlob Blob, string Name)? source,
        bool steppedUp,
        Guid? requestKey,
        CancellationToken cancellationToken)
    {
        // The body may be run again after a lost connection: nothing of the attempt before stays.
        db.DiscardChanges();
        audit.Discard();
        await CountLimits.LockAsync(db, LimitLock, null, cancellationToken);
        var request = RequestOf(parameters, format, source?.Name, source?.Blob.Size);
        var repeated = await FindRepeatedAsync(kind, requestKey, request, cancellationToken);
        if (!repeated.IsSuccess)
        {
            return repeated.Error;
        }

        if ((repeated.Value ?? await FindWaitingAsync(organizationId, person, stamp, kind, parameters, format, cancellationToken)) is { } earlier)
        {
            return earlier;
        }

        if (await CheckLimitsAsync(cancellationToken) is { } refusal)
        {
            return refusal;
        }

        // How large the file of an export will be nobody knows yet, so it is only asked whether any room is left; the room for a
        // given file is reserved already.
        if (kind.Direction == JobDirection.Export && await quota.CheckAsync(db, Kept, person, 1, 1, cancellationToken) is { } full)
        {
            return full;
        }

        var now = await store.NowAsync(cancellationToken);
        var id = Guid.CreateVersion7();
        var order = new JobOrder(
            id,
            organizationId,
            person,
            kind.Direction,
            kind.Name,
            kind.Version,
            format,
            JobSeals.HashOf(parameters),
            source?.Blob.Sha256,
            JwtTokenService.StampFingerprint(stamp),
            steppedUp,
            user.IpAddress,
            user.UserAgent,
            OdcTelemetry.CurrentTraceParent(),
            now);
        var job = new BackgroundJob(
            id,
            kind.Direction,
            kind.Name,
            kind.Version,
            person,
            Languages.Current,
            format,
            requestKey,
            seals.ProtectParameters(organizationId, id, parameters),
            seals.Seal(order),
            now);
        if (requestKey is not null)
        {
            job.Remember(seals.SealRequest(organizationId, id, request));
        }

        if (source is { } file)
        {
            job.TakeSource(file.Blob, file.Name);
        }

        db.Add(job);
        audit.Add(
            kind.Direction == JobDirection.Export ? AuditActions.JobExportOrdered : AuditActions.JobImportOrdered,
            nameof(BackgroundJob),
            id.ToString(),
            format is null ? kind.Name : $"{kind.Name}, {format}",
            AuditTrail.Organization);
        await db.SaveChangesAsync(cancellationToken);
        return job;
    }

    /// <summary>
    /// Finds the very same export of the person that no worker took yet (review R12-F01): its file will hold the data of the
    /// moment it is made, so one asked for again meanwhile would only be a second copy. One under way has read its data
    /// already, so a new order is another file.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="person">The person.</param>
    /// <param name="stamp">The security stamp of the account.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="parameters">The parameters as JSON.</param>
    /// <param name="format">The format.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or <see langword="null"/>.</returns>
    private async Task<BackgroundJob?> FindWaitingAsync(
        Guid organizationId,
        Guid person,
        string? stamp,
        JobKind kind,
        string parameters,
        string? format,
        CancellationToken cancellationToken)
    {
        if (kind.Direction != JobDirection.Export)
        {
            return null;
        }

        var name = kind.Name;
        var language = Languages.Current;
        var waiting = await db.Set<BackgroundJob>().AsNoTracking()
            .Where(j => j.RequestedById == person && j.State == JobState.Queued && j.Direction == JobDirection.Export && j.Kind == name && j.Format == format && j.Language == language)
            .OrderBy(static j => j.Id)
            .ToListAsync(cancellationToken);
        var digest = JobSeals.HashOf(parameters);
        var current = JwtTokenService.StampFingerprint(stamp);
        return waiting.Find(j => seals.OpenOrder(organizationId, j) is { } order
            && order.Version == kind.Version
            && string.Equals(order.Parameters, digest, StringComparison.Ordinal)
            && string.Equals(order.Stamp, current, StringComparison.Ordinal));
    }
}
