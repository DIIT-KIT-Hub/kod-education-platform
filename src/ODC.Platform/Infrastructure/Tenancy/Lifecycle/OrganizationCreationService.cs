using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Creates the organizations the requests registered (review I7.7): the database, its roles, the migrations and the
/// root unit run here, outside any request, so a client that goes away cancels nothing. It wakes on a signal of the
/// request and every <see cref="Period"/>, so a creation a stopped server or another server left is finished too; a lock
/// per organization keeps two servers from working on one. The same rounds finish the deletions a request began and did
/// not finish (<see cref="FinishDeletionsAsync"/>), so a deletion cut off by its client waits for no restart.
/// </summary>
/// <param name="scopeFactory">Creates the scope of each creation.</param>
/// <param name="queue">The signals of new registrations.</param>
/// <param name="logger">The logger.</param>
public sealed partial class OrganizationCreationService(IServiceScopeFactory scopeFactory, OrganizationCreationQueue queue, ILogger<OrganizationCreationService> logger) : BackgroundService
{
    /// <summary>
    /// The longest pause between two rounds.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Runs one round: finishes every organization still being created that no other server works on.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many organizations this round created.</returns>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        List<Guid> waiting;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            waiting = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking()
                .Where(static o => o.State == OrganizationState.Creating)
                .OrderBy(static o => o.CreatedAt)
                .Select(static o => o.Id)
                .ToListAsync(cancellationToken);
        }

        var created = 0;
        foreach (var id in waiting)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<OrganizationProvisioning>().FinishCreationAsync(id, cancellationToken))
            {
                created++;
            }
        }

        await FinishDeletionsAsync(cancellationToken);
        return created;
    }

    /// <summary>
    /// Finishes the deletions no request finished (a client or a proxy that gave up cancelled it, the server stopped, a
    /// step failed; review R5-Q03): each under the lock of its organization, so the request still at work on one, or
    /// another server, is left to it. A failure is logged and the next round tries again.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many organizations this round deleted.</returns>
    public async Task<int> FinishDeletionsAsync(CancellationToken cancellationToken)
    {
        List<(Guid Id, string Code)> deleting;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            deleting = (await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking()
                .Where(static o => o.State == OrganizationState.Deleting)
                .OrderBy(static o => o.CreatedAt)
                .Select(static o => new { o.Id, o.Code })
                .ToListAsync(cancellationToken))
                .Select(static o => (o.Id, o.Code))
                .ToList();
        }

        var deleted = 0;
        foreach (var (id, code) in deleting)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<OrganizationProvisioning>().FinishDeletionAsync(id, wait: false, cancellationToken))
                {
                    deleted++;
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                LogDeletionFailed(logger, code, exception);
            }
        }

        return deleted;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogRoundFailed(logger, exception);
            }

            try
            {
                await queue.WaitAsync(Period, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>
    /// Logs that a round failed (the master database did not answer); the next one tries again.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A round of the creation of organizations failed")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs that the deletion of an organization failed (it stays being deleted; the next round tries again).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The deletion of the organization {Code} failed; the next round tries again")]
    private static partial void LogDeletionFailed(ILogger logger, string code, Exception exception);
}
