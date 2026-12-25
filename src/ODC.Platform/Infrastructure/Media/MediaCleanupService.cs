using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.Infrastructure.Media;

/// <summary>
/// Periodically cleans the storage, a day after the fact:
/// <list type="bullet">
/// <item>images nobody uses: news images not attached to an article (uploaded into an editor that was never saved, or
/// left by a deleted article) and replaced or abandoned profile photos;</item>
/// <item>image files without a row (the row's save failed after the files were written);</item>
/// <item>temporary files of interrupted writes (<c>*.tmp</c>) anywhere in the private storage.</item>
/// </list>
/// </summary>
/// <param name="scopeFactory">Creates scopes for the database context.</param>
/// <param name="storage">The image storage.</param>
/// <param name="options">The storage settings.</param>
/// <param name="environment">The host environment.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class MediaCleanupService(
    IServiceScopeFactory scopeFactory,
    IMediaStorage storage,
    IOptions<StorageOptions> options,
    IHostEnvironment environment,
    TimeProvider timeProvider,
    ILogger<MediaCleanupService> logger) : BackgroundService
{
    /// <summary>
    /// The most images (or orphan files) handled in one run.
    /// </summary>
    private const int Batch = 500;

    /// <summary>
    /// The cleanup period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(6);

    /// <summary>
    /// How long an unused image or a file without a row is kept (an editor may still be open, a save may be running).
    /// </summary>
    private static readonly TimeSpan Grace = TimeSpan.FromDays(1);

    /// <summary>
    /// Deletes the files of images that have no row, written before a time.
    /// </summary>
    /// <param name="db">The master database.</param>
    /// <param name="storage">The image storage.</param>
    /// <param name="before">Only files written before this time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many images' files were deleted.</returns>
    internal static async Task<int> DeleteOrphansAsync(MasterDbContext db, IMediaStorage storage, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var deleted = 0;
        await foreach (var chunk in storage.ListWrittenBeforeAsync(before, cancellationToken).Take(Batch * 10).Chunk(Batch).WithCancellation(cancellationToken))
        {
            var known = await db.MediaFiles.Where(m => chunk.Contains(m.Id)).Select(static m => m.Id).ToListAsync(cancellationToken);
            foreach (var id in chunk.Except(known))
            {
                await storage.DeleteAsync(id, cancellationToken);
                deleted++;
            }
        }

        return deleted;
    }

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
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
                var before = timeProvider.GetUtcNow() - Grace;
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

                var orphans = await DeleteOrphansAsync(db, storage, before, stoppingToken);
                var temporary = SweepTemporaryFiles(StorageOptions.RootOf(options.Value, environment), before);
                if (orphans + temporary > 0)
                {
                    LogSwept(logger, orphans, temporary);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs the number of deleted images.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number of deleted images.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} unused images")]
    private static partial void LogCleaned(ILogger logger, int count);

    /// <summary>
    /// Logs the files left by failed or interrupted work.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="orphans">The images whose files had no row.</param>
    /// <param name="temporary">The temporary files.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted the files of {Orphans} images without a row and {Temporary} temporary files")]
    private static partial void LogSwept(ILogger logger, int orphans, int temporary);

    /// <summary>
    /// Logs a cleanup failure.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Storage cleanup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
