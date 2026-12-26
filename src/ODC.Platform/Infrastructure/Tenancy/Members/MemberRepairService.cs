namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Writes the member copies that are due (<see cref="MemberRepairs"/>) every <see cref="Interval"/>: the last sign-ins,
/// the copies an organization's database refused and those of a request cut off after its commit. All it needs is in the
/// databases, so it is the worker's; two processes at once take different rows.
/// </summary>
/// <param name="copies">Writes the copies.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class MemberRepairService(MemberCopies copies, TimeProvider time, ILogger<MemberRepairService> logger) : BackgroundService
{
    /// <summary>
    /// How often the due copies are written.
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await copies.RepairAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogFailed(logger, exception);
            }
        }
    }

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Writing the due member copies failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
