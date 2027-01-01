using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Periodically cleans the storage, a day after the fact and the images without a row after a month:
/// <list type="bullet">
/// <item>images nobody uses: news images not attached to an article (uploaded into an editor that was never saved, or
/// left by a deleted article) and replaced or abandoned profile photos;</item>
/// <item>image files without a row (the row's save failed after the files were written), a part of the storage each round
/// (<see cref="OrphanSweep"/>);</item>
/// <item>temporary files of interrupted writes (<c>*.tmp</c>) anywhere in the private storage.</item>
/// </list>
/// Images are deleted only once this process found the platform's audit trail whole (<see cref="AuditTrails.IsFoundWhole"/>):
/// a master database put back to an earlier moment does not know what uses them (review R5-E02).
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="storage">The image storage.</param>
/// <param name="sweep">Walks through the stored images.</param>
/// <param name="options">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="claim">Tells whether another cabinet works with the same images.</param>
/// <param name="trails">Tells whether the database is the one the images were written with.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class MediaCleanupService(
    IServiceScopeFactory scopeFactory,
    IMediaStorage storage,
    OrphanSweep sweep,
    IOptions<StorageOptions> options,
    IHostEnvironment environment,
    StorageClaim claim,
    AuditTrails trails,
    MaintenancePause pause,
    TimeProvider timeProvider,
    ILogger<MediaCleanupService> logger) : BackgroundService
{
    /// <summary>
    /// What the images are called where the sweeps are counted and remembered.
    /// </summary>
    internal const string Kind = "media";

    /// <summary>
    /// The most unused images deleted in one run.
    /// </summary>
    private const int Batch = 500;

    /// <summary>
    /// The cleanup period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(6);

    /// <summary>
    /// How long an unused image or a temporary file is kept (an editor may still be open, a write may be running).
    /// </summary>
    private static readonly TimeSpan Grace = TimeSpan.FromDays(1);

    /// <summary>
    /// The stored images as the walk through the storage sees them, each named by its identifier.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="storage">The image storage.</param>
    /// <returns>The images.</returns>
    internal static SweptFiles ImagesOf(MasterDbContext db, IMediaStorage storage) => new(
        Kind,
        (after, token) => storage.ListAsync(after is null ? null : IdOf(after), token).Select(static image => new ListedFile(KeyOf(image.Id), image.WrittenAt)),
        async (keys, token) =>
        {
            var ids = keys.Select(IdOf).ToList();
            var known = await db.MediaFiles.Where(m => ids.Contains(m.Id)).Select(static m => m.Id).ToListAsync(token);
            return known.Select(KeyOf).ToHashSet(StringComparer.Ordinal);
        },
        (key, token) => storage.DeleteAsync(IdOf(key), token));

    /// <summary>
    /// Deletes temporary files of interrupted writes.
    /// </summary>
    /// <param name="root">The storage root.</param>
    /// <param name="before">Only files written before this time.</param>
    /// <returns>How many files were deleted.</returns>
    internal static int SweepTemporaryFiles(string root, DateTimeOffset before)
    {
        if (!Directory.Exists(root))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var path in Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories))
        {
            if (File.GetLastWriteTimeUtc(path) < before.UtcDateTime)
            {
                try
                {
                    File.Delete(path);
                    deleted++;
                }
                catch (IOException)
                {
                    // Still open by a write that is taking long; the next run sees it again.
                }
            }
        }

        return deleted;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(StoredFileOrphanService.FirstDelay, timeProvider, stoppingToken);
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                var before = timeProvider.GetUtcNow() - Grace;
                var temporary = SweepTemporaryFiles(StorageOptions.RootOf(options.Value, environment), before);
                if (temporary > 0)
                {
                    LogSwept(logger, temporary);
                }

                if (!trails.IsFoundWhole(null))
                {
                    continue;
                }

                if (!await claim.RenewAsync(stoppingToken))
                {
                    LogForeign(logger);
                    continue;
                }

                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
                var unused = await db.MediaFiles
                    .Where(m => m.CreatedAt < before)
                    .Where(m => m.Purpose == MediaPurpose.News
                        ? m.NewsArticleId == null
                        : !db.Users.Any(u => u.PhotoId == m.Id))
                    .OrderBy(static m => m.CreatedAt)
                    .Select(static m => m.Id)
                    .Take(Batch)
                    .ToListAsync(stoppingToken);
                if (unused.Count > 0)
                {
                    await db.MediaFiles.Where(m => unused.Contains(m.Id)).ExecuteDeleteAsync(stoppingToken);
                    foreach (var id in unused)
                    {
                        await storage.DeleteAsync(id, stoppingToken);
                    }

                    LogCleaned(logger, unused.Count);
                }

                await sweep.RunAsync(db, ImagesOf(db, storage), "platform", stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// The name of an image in the walk.
    /// </summary>
    /// <param name="id">The image identifier.</param>
    /// <returns>The name.</returns>
    private static string KeyOf(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>
    /// The image a name of the walk means.
    /// </summary>
    /// <param name="key">The name.</param>
    /// <returns>The image identifier.</returns>
    private static Guid IdOf(string key) => Guid.ParseExact(key, "N");

    /// <summary>
    /// Logs the number of deleted images.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of deleted images.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} unused images")]
    private static partial void LogCleaned(ILogger logger, int count);

    /// <summary>
    /// Logs the temporary files left by interrupted writes.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="temporary">How many were deleted.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Temporary} temporary files of interrupted writes")]
    private static partial void LogSwept(ILogger logger, int temporary);

    /// <summary>
    /// Logs images left alone since another cabinet works with them.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The images are not cleaned up: another cabinet works, or may work, with the same object storage (cabinet.json), and this one's database does not know its images")]
    private static partial void LogForeign(ILogger logger);

    /// <summary>
    /// Logs a cleanup failure.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Storage cleanup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
