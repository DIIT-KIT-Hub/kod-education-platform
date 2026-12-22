using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Seeding;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Lifecycle;

/// <summary>
/// Creates the organizations the requests registered (review I7.7): the database, its roles, the migrations and the
/// root unit run here, outside any request, so a client that goes away cancels nothing. It wakes on a signal of the
/// request and every <see cref="Period"/>, so a creation a stopped server or another server left is finished too; a lock
/// per organization keeps two servers from working on one. The same rounds finish the deletions a request began and did
/// not finish (<see cref="FinishDeletionsAsync"/>), so a deletion cut off by its client waits for no restart; a deletion
/// that keeps failing is tried again after growing pauses (<see cref="PauseAfter"/>), not at every round (review
/// R4-V04). The rounds also prepare the organizations a start put off because another operation held their lifecycle
/// lock (<see cref="PrepareDeferredAsync"/>, review R4-Y04).
/// </summary>
/// <param name="scopeFactory">Creates the scope of each creation.</param>
/// <param name="queue">The signals of new registrations.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
public sealed partial class OrganizationCreationService(IServiceScopeFactory scopeFactory, OrganizationCreationQueue queue, TimeProvider time, ILogger<OrganizationCreationService> logger) : BackgroundService
{
    /// <summary>
    /// The longest pause between two rounds.
    /// </summary>
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The longest pause before a failing deletion is tried again.
    /// </summary>
    public static readonly TimeSpan LongestPause = TimeSpan.FromHours(1);

    /// <summary>
    /// The failed attempts of each deletion this server tried and when it may try it next (memory of this server: a
    /// restart tries every deletion again at once, the start does too).
    /// </summary>
    private readonly ConcurrentDictionary<Guid, (int Failures, DateTimeOffset Next)> _failedDeletions = new();

    /// <summary>
    /// The pause after a number of failed attempts of a deletion: a round's period, doubled for every further failure, at
    /// most <see cref="LongestPause"/>.
    /// </summary>
    /// <param name="failures">The failed attempts so far (at least 1).</param>
    /// <returns>The pause before the next attempt.</returns>
    public static TimeSpan PauseAfter(int failures)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(failures, 1);
        var doublings = Math.Min(failures - 1, 16);
        var pause = Period * Math.Pow(2, doublings);
        return pause < LongestPause ? pause : LongestPause;
    }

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
        await PrepareDeferredAsync(cancellationToken);
        return created;
    }

    /// <summary>
    /// Prepares the organizations whose preparation the start put off (review R4-Y04): another operation held their
    /// lifecycle lock longer than the start waits. Each whose lock is free now is prepared and serves again; a failure is
    /// logged and leaves it unavailable, like a failure at the start.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were prepared.</returns>
    public async Task<int> PrepareDeferredAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<OrganizationSchema>()?.GetDeferredOrganizations() is not { Count: > 0 }
            || scope.ServiceProvider.GetService<DatabaseInitializer>() is not { } initializer)
        {
            return 0;
        }

        return await initializer.PrepareDeferredAsync(cancellationToken);
    }

    /// <summary>
    /// Finishes the deletions that are due — decided days ago (<see cref="Organization.DeleteAfter"/>, audit DB-01) or
    /// not finished by their request (a client or a proxy that gave up cancelled it, the server stopped, a
    /// step failed; review R5-Q03): each under the lock of its organization, so the request still at work on one, or
    /// another server, is left to it; one whose trail the operator is archiving is left for the next round without a wait
    /// (review R4-W05: the archiving of a large trail would hold up the creations and every other deletion). A failure is
    /// kept for the organization's card (<see cref="Organization.DeletionError"/>), logged and tried again after a pause that grows with every failure
    /// (<see cref="PauseAfter"/>, review R4-V04: every attempt reads and exports the whole trail). One without the sealed
    /// decision of an administrator is refused by <see cref="OrganizationProvisioning.RemoveAsync"/> and logged alike.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many organizations this round deleted.</returns>
    public async Task<int> FinishDeletionsAsync(CancellationToken cancellationToken)
    {
        List<(Guid Id, string Code)> deleting;
        var round = time.GetUtcNow();
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            deleting = (await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Organizations.AsNoTracking()
                .Where(o => o.State == OrganizationState.Deleting && (o.DeleteAfter == null || o.DeleteAfter <= round))
                .OrderBy(static o => o.CreatedAt)
                .Select(static o => new { o.Id, o.Code })
                .ToListAsync(cancellationToken))
                .Select(static o => (o.Id, o.Code))
                .ToList();
        }

        // What is no longer being deleted needs no pause.
        foreach (var gone in _failedDeletions.Keys.Where(k => !deleting.Exists(d => d.Id == k)).ToList())
        {
            _failedDeletions.TryRemove(gone, out _);
        }

        var deleted = 0;
        foreach (var (id, code) in deleting)
        {
            var now = time.GetUtcNow();
            if (_failedDeletions.TryGetValue(id, out var failed) && now < failed.Next)
            {
                // It failed a moment ago: every attempt exports the whole trail again, so it waits (review R4-V04).
                continue;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                if (await scope.ServiceProvider.GetRequiredService<OrganizationProvisioning>().FinishDeletionAsync(id, wait: false, cancellationToken))
                {
                    deleted++;
                }

                _failedDeletions.TryRemove(id, out _);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var failures = failed.Failures + 1;
                var pause = PauseAfter(failures);
                _failedDeletions[id] = (failures, time.GetUtcNow() + pause);
                LogDeletionFailed(logger, code, failures, pause, exception);
            }
        }

        return deleted;
    }

    /// <summary>
    /// The failed attempts of a deletion this server counts and when it tries it next.
    /// </summary>
    /// <param name="organization">The organization being deleted.</param>
    /// <returns>The failures and the next attempt, or <see langword="null"/> when its last attempt did not fail.</returns>
    internal (int Failures, DateTimeOffset Next)? DeletionPauseOf(Guid organization)
        => _failedDeletions.TryGetValue(organization, out var failed) ? failed : null;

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
    /// Logs that the deletion of an organization failed (it stays being deleted; a later round tries again).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="failures">The failed attempts so far.</param>
    /// <param name="pause">How long it waits for the next attempt.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The deletion of the organization {Code} failed (attempt {Failures}); it is tried again in {Pause}")]
    private static partial void LogDeletionFailed(ILogger logger, string code, int failures, TimeSpan pause, Exception exception);
}
