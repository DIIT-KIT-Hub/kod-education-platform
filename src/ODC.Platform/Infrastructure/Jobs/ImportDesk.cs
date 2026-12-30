using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// <see cref="IImportDesk"/>: the permission and the confirmation of the kind, the file's name, size and first bytes, the
/// room for it and the malware scan, in this order and outside any transaction; then the file is stored encrypted and the
/// order written.
/// </summary>
/// <param name="services">The services of the request (the import of a module is made from them).</param>
/// <param name="kinds">The kinds.</param>
/// <param name="orders">Writes the orders.</param>
/// <param name="db">The organization's database.</param>
/// <param name="user">The person.</param>
/// <param name="stepUp">Tells of a fresh confirmation.</param>
/// <param name="files">The private files.</param>
/// <param name="quota">The room for files.</param>
/// <param name="scan">The malware scan.</param>
/// <param name="store">The queue.</param>
internal sealed class ImportDesk(
    IServiceProvider services,
    JobKinds kinds,
    JobOrders orders,
    OrganizationDbContext db,
    ICurrentUser user,
    IStepUp stepUp,
    IFileStorage files,
    StorageQuota quota,
    IUploadScan scan,
    JobStore store) : IImportDesk
{
    /// <summary>
    /// How many choices may come with a file.
    /// </summary>
    private const int MaxOptions = 20;

    /// <summary>
    /// The longest name or value of a choice.
    /// </summary>
    private const int MaxOptionLength = 500;

    /// <summary>
    /// What the scan calls these files.
    /// </summary>
    private const string ScanKind = "import";

    /// <summary>
    /// The bytes the files of a job take.
    /// </summary>
    private static readonly Expression<Func<BackgroundJob, long?>> SizeOf = static j
        => (j.SourceStorageKey == null ? 0 : j.SourceSize ?? 0) + (j.ResultStorageKey == null ? 0 : j.ResultSize ?? 0);

    /// <summary>
    /// Gets how much the files of the jobs take: the given ones and the prepared ones.
    /// </summary>
    private StoredSizes Kept => new(
        StorageArea.Jobs,
        async (owner, token) => await db.Set<BackgroundJob>().Where(j => j.RequestedById == owner).SumAsync(SizeOf, token) ?? 0,
        async token => await db.Set<BackgroundJob>().SumAsync(SizeOf, token) ?? 0);

    /// <inheritdoc />
    public async Task<Result<JobDto>> OrderAsync(string kind, FileUpload upload, IReadOnlyDictionary<string, string> options, Guid? requestKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(upload);
        ArgumentNullException.ThrowIfNull(options);
        if (kinds.Find(JobDirection.Import, kind) is not ImportJobKind known)
        {
            return Error.NotFound();
        }

        var import = known.Create(services);
        if (!orders.CanOrder || !user.Has(import.Permission))
        {
            return Error.Forbidden();
        }

        if (import.RequiresStepUp && await stepUp.RefusalAsync(cancellationToken) is { } unconfirmed)
        {
            return unconfirmed;
        }

        var repeated = await orders.FindRepeatedAsync(known, requestKey, cancellationToken);
        if (!repeated.IsSuccess)
        {
            return repeated.Error;
        }

        if (repeated.Value is { } earlier)
        {
            return JobMapping.ToDto(earlier, await store.NowAsync(cancellationToken));
        }

        var name = Guard.FileName(upload.FileName, BackgroundJob.FileNameMaxLength);
        var refusal = CheckOptions(options) ?? await CheckFileAsync(import, upload, name, cancellationToken) ?? await orders.CheckLimitsAsync(cancellationToken);
        if (refusal is not null)
        {
            return refusal;
        }

        return await TakeAsync(known, import, upload, name, JobJson.Write(options.ToDictionary(StringComparer.Ordinal)), requestKey, cancellationToken);
    }

    /// <summary>
    /// Checks the choices: what each of them means is the import's.
    /// </summary>
    /// <param name="options">The choices.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? CheckOptions(IReadOnlyDictionary<string, string> options)
        => options.Count > MaxOptions || options.Any(static o => o.Key.Length is 0 or > MaxOptionLength || o.Value.Length > MaxOptionLength || o.Key.Contains('\0') || o.Value.Contains('\0'))
            ? Error.Validation(Texts.T("Параметри імпорту вказано неправильно. Оновіть сторінку та спробуйте ще раз."))
            : null;

    /// <summary>
    /// Checks the file without reading it: its extension, its size and that its first bytes are of that type.
    /// </summary>
    /// <param name="import">The import.</param>
    /// <param name="upload">The file.</param>
    /// <param name="name">Its name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static async Task<Error?> CheckFileAsync(IImportJob import, FileUpload upload, string name, CancellationToken cancellationToken)
    {
        if (upload.Length <= 0)
        {
            return Error.Validation(Texts.T("Файл порожній."));
        }

        if (upload.Length > import.MaxSize)
        {
            return Error.Validation(Texts.T("Розмір файлу перевищує {0} МБ.", import.MaxSize / 1024 / 1024));
        }

        var extension = Path.GetExtension(name).ToLowerInvariant();
        if (!import.Extensions.Contains(extension))
        {
            return Error.Validation(Texts.T("Для цього імпорту потрібен файл у форматі {0}.", string.Join(", ", import.Extensions)));
        }

        return await FileSignatures.MatchesAsync(upload.Content, name, cancellationToken) ? null : FileSignatures.Mismatch(name);
    }

    /// <summary>
    /// Finds room for the file, has it scanned, stores it and orders the job.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="import">The import.</param>
    /// <param name="upload">The file.</param>
    /// <param name="name">Its name.</param>
    /// <param name="parameters">The choices as JSON.</param>
    /// <param name="requestKey">The key of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or the refusal.</returns>
    private async Task<Result<JobDto>> TakeAsync(ImportJobKind kind, IImportJob import, FileUpload upload, string name, string parameters, Guid? requestKey, CancellationToken cancellationToken)
    {
        var room = await quota.ReserveAsync(db, Kept, user.Id!.Value, upload.Length, cancellationToken);
        if (!room.IsSuccess)
        {
            return room.Error;
        }

        await using var lease = room.Value;
        if (await scan.RefuseAsync(upload with { FileName = name }, ScanKind, AuditTrail.Organization, cancellationToken) is { } infected)
        {
            return infected;
        }

        var blob = await files.SaveAsync(upload.Content, JobFileReferences.StorageCategory, import.MaxSize, cancellationToken);
        var isTaken = false;
        try
        {
            var ordered = await orders.AddAsync(kind, parameters, null, (blob, name), import.RequiresStepUp, requestKey, cancellationToken);
            if (!ordered.IsSuccess)
            {
                return ordered.Error;
            }

            // Another request with the same key was first: its file is the job's, and this one goes.
            isTaken = string.Equals(ordered.Value.SourceStorageKey, blob.StorageKey, StringComparison.Ordinal);
            return JobMapping.ToDto(ordered.Value, await store.NowAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is DbUpdateException or OperationCanceledException)
        {
            // Whether the order was committed is not known: a file nobody names is swept away a month later.
            isTaken = true;
            throw;
        }
        finally
        {
            if (!isTaken)
            {
                await files.DeleteAsync(blob.StorageKey, CancellationToken.None);
            }
        }
    }
}
