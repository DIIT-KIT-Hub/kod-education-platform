using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// At the start and every hour ends the keys whose time ran out or whose owner's account changed (they stopped working at
/// that very moment: this only writes it down), and deletes those that ended long ago and those of erased people.
/// </summary>
/// <param name="scopeFactory">Opens a scope for a round.</param>
/// <param name="options">The limits of the keys.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ApiKeyRetentionService(
    IServiceScopeFactory scopeFactory,
    IOptions<ApiKeyOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<ApiKeyRetentionService> logger) : BackgroundService
{
    /// <summary>
    /// How often the keys are looked through.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(1);

    /// <summary>
    /// Ends and deletes what is due.
    /// </summary>
    /// <param name="services">The services of a scope.</param>
    /// <param name="retentionDays">How many days an ended key is kept.</param>
    /// <param name="now">The current moment.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of the keys ended and deleted.</returns>
    internal static async Task<(int Ended, int Deleted)> RunOnceAsync(IServiceProvider services, int retentionDays, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<MasterDbContext>();
        var ending = services.GetRequiredService<ApiKeyEnding>();
        var open = await (from k in db.ApiKeys.AsNoTracking()
                          join u in db.Users.AsNoTracking() on k.UserId equals u.Id
                          where k.EndedAt == null
                          orderby k.Id
                          select new { k.Id, k.ExpiresAt, k.SecurityStamp, Current = u.SecurityStamp, Works = u.IsActive && u.PasswordHash != null }).ToListAsync(cancellationToken);
        var ended = 0;
        foreach (var key in open)
        {
            var changed = !key.Works || !string.Equals(key.SecurityStamp, JwtTokenService.StampFingerprint(key.Current), StringComparison.Ordinal);
            if ((key.ExpiresAt <= now || changed) && await ending.EndAsync(key.Id, key.ExpiresAt <= now ? ApiKeyEnd.Expired : ApiKeyEnd.AccountChanged, cancellationToken))
            {
                ended++;
            }
        }

        var cutoff = now.AddDays(-retentionDays);
        var deleted = await db.ApiKeys.Where(k => k.EndedAt != null && k.EndedAt <= cutoff).OrderBy(static k => k.EndedAt).ExecuteDeleteInBatchesAsync(BatchedDeletes.DefaultSize, cancellationToken);

        // A name a person gave a key goes with the person.
        var erased = db.Users.Where(static u => u.Email!.EndsWith(User.AnonymizedDomain)).Select(static u => u.Id);
        deleted += await db.ApiKeys.Where(k => erased.Contains(k.UserId)).ExecuteDeleteAsync(cancellationToken);
        return (ended, deleted);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Period, time);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var (ended, deleted) = await RunOnceAsync(scope.ServiceProvider, options.Value.RetentionDays, time.GetUtcNow(), stoppingToken);
                if (ended + deleted > 0)
                {
                    LogDone(logger, ended, deleted);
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
    /// Logs a round that changed something.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="ended">The number of ended keys.</param>
    /// <param name="deleted">The number of deleted keys.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "API keys: {Ended} ended, {Deleted} past their retention deleted")]
    private static partial void LogDone(ILogger logger, int ended, int deleted);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking through the API keys failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
