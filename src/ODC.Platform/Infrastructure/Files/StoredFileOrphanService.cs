using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Files;

namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// A quarter of an hour after the start and then every six hours deletes the private files no row names (<see cref="OrphanSweep"/>): of every category the
/// modules keep (<see cref="IStoredFileReferences"/>), the platform's by the master database and each ready organization's by
/// its own. They are nobody's: a log line and a metric tell of them, never the audit trail. A category or an organization
/// that fails is logged and left for the next round, and one whose restore is unfinished is left alone: its database and its
/// files may not belong together yet. So is a database whose audit trail this process did not find whole since its start
/// (<see cref="AuditTrails.IsFoundWhole"/>): it may be older than its files.
/// </summary>
/// <param name="references">Which files the modules' rows name.</param>
/// <param name="sweep">Walks through the files.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs work in an organization.</param>
/// <param name="scopeFactory">Creates scopes for the platform's files.</param>
/// <param name="stores">Where the files are.</param>
/// <param name="claim">Tells whether another cabinet works with the same files.</param>
/// <param name="trails">Tells whether a database is the one the files were written with.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class StoredFileOrphanService(
    IEnumerable<IStoredFileReferences> references,
    OrphanSweep sweep,
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IServiceScopeFactory scopeFactory,
    BlobStores stores,
    StorageClaim claim,
    AuditTrails trails,
    MaintenancePause pause,
    TimeProvider timeProvider,
    ILogger<StoredFileOrphanService> logger) : BackgroundService
{
    /// <summary>
    /// How long the first round waits after the start: the trails are verified meanwhile (<see cref="AuditCheckpointService"/>).
    /// </summary>
    internal static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The sweep period.
    /// </summary>
    private static readonly TimeSpan Period = TimeSpan.FromHours(6);

    /// <summary>
    /// The files of a category in a unit of work.
    /// </summary>
    /// <param name="named">Which files the module's rows name.</param>
    /// <param name="category">The category.</param>
    /// <param name="db">The database of the rows.</param>
    /// <param name="storage">The storage of the unit of work.</param>
    /// <returns>The files.</returns>
    internal static SweptFiles FilesOf(IStoredFileReferences named, string category, DbContext db, IFileStorage storage) => new(
        category,
        (after, token) => storage.ListAsync(category, after, token),
        (keys, token) => named.FindAsync(db, keys, token),
        storage.DeleteAsync)
    {
        Grace = named.GraceOf(category) ?? OrphanSweep.Grace,
        Prepare = (now, token) => named.PrepareAsync(category, db, now, token),
    };

    /// <summary>
    /// Sweeps the platform's files and those of every ready organization once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    internal async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var kept = references.SelectMany(static r => r.Categories.Select(category => (References: r, Category: category))).ToList();
        var deleted = 0;
        if (await IsTrustedAsync(null, "platform", cancellationToken))
        {
            foreach (var (named, category) in kept.Where(static k => LocalFileStorage.PlatformCategories.Contains(k.Category)))
            {
                deleted += await SweepPlatformAsync(named, category, cancellationToken);
            }
        }

        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            if (!await IsTrustedAsync(organization.Id, organization.Code, cancellationToken))
            {
                continue;
            }

            foreach (var (named, category) in kept.Where(static k => !LocalFileStorage.PlatformCategories.Contains(k.Category)))
            {
                var (_, count) = await scopes.TryRunAsync(organization, services => SweepAsync(services, organization, named, category, cancellationToken), cancellationToken);
                deleted += count;
            }
        }

        return deleted;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(FirstDelay, timeProvider, stoppingToken);
        using var timer = new PeriodicTimer(Period, timeProvider);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs a failed sweep.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sweep of the stored files without a row failed; the next one tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    /// <summary>
    /// Logs a category of the platform's files that failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The exception.</param>
    /// <param name="category">The category.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The sweep of the platform's files of the category {Category} failed; the next one tries again")]
    private static partial void LogPlatformFailed(ILogger logger, Exception exception, string category);

    /// <summary>
    /// Logs files left alone since the trail of their database was not found whole.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="owner">The organization's code or <c>platform</c>.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "The stored files of {Owner} are not swept: this process has not found the audit trail of their database whole since its start, so the database may be older than the files")]
    private static partial void LogLeftAlone(ILogger logger, string owner);

    /// <summary>
    /// Logs files left alone since another cabinet works with them.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="owner">The organization's code or <c>platform</c>.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The stored files of {Owner} are not swept: another cabinet works, or may work, with the same object storage (cabinet.json), and this one's database does not know its files")]
    private static partial void LogForeign(ILogger logger, string owner);

    /// <summary>
    /// Whether a restore of an owner's files is unfinished: its marker stands beside them, in either store.
    /// </summary>
    /// <param name="owner">What the names of the owner's files begin with, without the slash.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> IsRestoringAsync(string owner, CancellationToken cancellationToken)
        => await stores.Current.FindAsync(owner + OrganizationBackups.RestoringSuffix, cancellationToken) is not null;

    /// <summary>
    /// Whether a database is known to be the one its files were written with, and nobody else works with them; else its files
    /// are left alone, and the log says so.
    /// </summary>
    /// <param name="organizationId">The organization, or <see langword="null"/> for the platform.</param>
    /// <param name="owner">The organization's code or <c>platform</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<bool> IsTrustedAsync(Guid? organizationId, string owner, CancellationToken cancellationToken)
    {
        if (!trails.IsFoundWhole(organizationId))
        {
            LogLeftAlone(logger, owner);
            return false;
        }

        if (!await claim.RenewAsync(cancellationToken))
        {
            LogForeign(logger, owner);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Sweeps a category of an organization's files.
    /// </summary>
    /// <param name="services">The services of a scope with the organization entered.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="named">Which files the module's rows name.</param>
    /// <param name="category">The category.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> SweepAsync(IServiceProvider services, Organization organization, IStoredFileReferences named, string category, CancellationToken cancellationToken)
    {
        if (await IsRestoringAsync(BlobNames.RootOf(organization.Id), cancellationToken))
        {
            return 0;
        }

        var db = services.GetRequiredService<OrganizationDbContext>();
        return await sweep.RunAsync(db, FilesOf(named, category, db, services.GetRequiredService<IFileStorage>()), organization.Code, cancellationToken);
    }

    /// <summary>
    /// Sweeps a category of the platform's files; a failure leaves it for the next round.
    /// </summary>
    /// <param name="named">Which files the module's rows name.</param>
    /// <param name="category">The category.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> SweepPlatformAsync(IStoredFileReferences named, string category, CancellationToken cancellationToken)
    {
        try
        {
            if (await IsRestoringAsync(BlobNames.Platform.TrimEnd('/'), cancellationToken))
            {
                return 0;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            return await sweep.RunAsync(db, FilesOf(named, category, db, scope.ServiceProvider.GetRequiredService<IFileStorage>()), "platform", cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogPlatformFailed(logger, exception, category);
            return 0;
        }
    }
}
