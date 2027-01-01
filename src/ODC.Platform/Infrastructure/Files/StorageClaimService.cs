namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// Renews the mark of this cabinet in its object storage while it works (<see cref="StorageClaim"/>, review R5-E01), and
/// tells of another cabinet that works with the same files.
/// </summary>
/// <param name="stores">Where the files are: a folder has no mark.</param>
/// <param name="claim">The mark.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class StorageClaimService(BlobStores stores, StorageClaim claim, TimeProvider timeProvider, ILogger<StorageClaimService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (stores.IsFolder)
        {
            return;
        }

        // Each trouble is told as it begins, not every two minutes.
        var holder = StorageHolder.Own;
        var isRenewed = true;
        using var timer = new PeriodicTimer(StorageClaim.Renewal, timeProvider);
        do
        {
            try
            {
                var found = await claim.ClaimAsync(stoppingToken);
                if (found != holder && found == StorageHolder.Foreign)
                {
                    LogForeign(logger);
                }
                else if (found != holder && found == StorageHolder.Unclear)
                {
                    LogUnclear(logger);
                }

                holder = found;
                isRenewed = true;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                if (isRenewed)
                {
                    LogFailed(logger, exception);
                }

                isRenewed = false;
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs another cabinet in the same storage.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "Another cabinet works with the same files (cabinet.json in Storage:S3): a file one of them deletes is gone for the other, and this one does not sweep them. Stop one of them and give it a bucket or a prefix of its own")]
    private static partial void LogForeign(ILogger logger);

    /// <summary>
    /// Logs a mark that may be this cabinet's own.
    /// </summary>
    /// <param name="logger">The logger.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The mark in the object storage (cabinet.json) names another start of this PostgreSQL server: this cabinet wrote it before a restart, or this is a copy of the machine and the cabinet it was copied from still works. Nothing is swept until nobody renewed the mark for ten minutes")]
    private static partial void LogUnclear(ILogger logger);

    /// <summary>
    /// Logs a mark that was not renewed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">Why.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The mark of this cabinet in its object storage was not renewed; without a fresh one a restore elsewhere with the same settings is not refused. Tried again every two minutes")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
