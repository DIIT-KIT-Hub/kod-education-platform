using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The stored files of the signing tool no row names are deleted a day later: never one of a kept file, of a save under way
/// or of anything else.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class SignedFileOrphanTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_no_row_names_goes_after_a_day_and_the_kept_ones_and_other_folders_stay()
    {
        // A detached signature keeps two files: the signature and the signed file beside it.
        Assert.True((await SaveAsync()).IsSuccess);
        var kept = World.Files.In(SignedFileCleanup.Category);
        Assert.Equal(2, kept.Count);
        var document = await StoreAsync("documents");
        var orphan = await StoreAsync();

        World.Clock.Now += SignedFileOrphans.Grace;
        var young = await StoreAsync();
        Assert.Equal(0, await SweepAsync());

        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(1, await SweepAsync());

        Assert.Equal([orphan], World.Files.Deleted);
        Assert.Equal(kept.Append(document).Append(young).Order(StringComparer.Ordinal), World.Files.Stored.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(0, await SweepAsync());
    }

    [Fact]
    public async Task The_files_and_the_space_of_a_save_under_way_stay_and_those_of_one_that_died_go()
    {
        Assert.True((await World.As(World.ToolUser).Get<SignedFileQuota>().ReserveAsync(World.ToolUser.Id, 10, Token)).IsSuccess);
        await StoreAsync();
        World.Clock.Now += SignedFileQuota.ReservationLifetime - TimeSpan.FromMinutes(1);
        Assert.Equal(0, await SweepAsync());
        Assert.Single(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(Token));
        Assert.Single(World.Files.Stored);

        // Its process died: the space is free after the hour, the file goes after the day.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(0, await SweepAsync());
        Assert.Empty(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(Token));
        Assert.Single(World.Files.Stored);

        World.Clock.Now += SignedFileOrphans.Grace;
        Assert.Equal(1, await SweepAsync());
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task A_save_that_outlived_its_reservation_writes_no_row_after_the_sweep()
    {
        // What the sweep relies on: without its reservation a save cannot be committed, so no row ever names a file deleted.
        World.Verifier.Meanwhile = async () =>
        {
            World.Clock.Now += SignedFileQuota.ReservationLifetime;
            await SweepAsync();
        };

        Assert.Equal(ErrorType.Conflict, (await SaveAsync()).Failure());

        Assert.Empty(await World.Db.SignedFiles.AsNoTracking().ToListAsync(Token));
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task Only_one_server_sweeps_a_database_at_a_time()
    {
        await StoreAsync();
        World.Clock.Now += SignedFileOrphans.Grace + TimeSpan.FromMinutes(1);
        await using var other = World.OpenContext();
        await other.Database.OpenConnectionAsync(Token);
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({SignedFileOrphans.LockKey})", Token);

        Assert.Equal(0, await SweepAsync());
        Assert.Single(World.Files.Stored);

        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({SignedFileOrphans.LockKey})", Token);
        Assert.Equal(1, await SweepAsync());

        // The sweep gave its lock back.
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({SignedFileOrphans.LockKey})", Token);
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({SignedFileOrphans.LockKey})", Token);
    }

    [Fact]
    public async Task One_sweep_deletes_a_bounded_number_and_the_next_one_goes_on()
    {
        Assert.True((await SaveAsync()).IsSuccess);
        for (var i = 0; i < SignedFileOrphans.MaxDeletions + 3; i++)
        {
            await StoreAsync();
        }

        World.Clock.Now += SignedFileOrphans.Grace + TimeSpan.FromMinutes(1);

        Assert.Equal(SignedFileOrphans.MaxDeletions, await SweepAsync());
        Assert.Equal(3, await SweepAsync());
        Assert.Equal(2, World.Files.Stored.Count);
    }

    [Fact]
    public async Task A_file_the_disk_refuses_to_delete_stops_none_of_the_others()
    {
        var stuck = await StoreAsync();
        await StoreAsync();
        await StoreAsync();
        World.Files.RefusesToDelete = key => key == stuck;
        World.Clock.Now += SignedFileOrphans.Grace + TimeSpan.FromMinutes(1);

        Assert.Equal(2, await SweepAsync());
        Assert.Equal(stuck, Assert.Single(World.Files.Stored).Key);

        World.Files.RefusesToDelete = null;
        Assert.Equal(1, await SweepAsync());
    }

    [Fact]
    public async Task An_organization_that_fails_keeps_no_other_from_the_sweep_and_the_files_are_counted()
    {
        await StoreAsync();
        await StoreAsync();
        World.Clock.Now += SignedFileOrphans.Grace + TimeSpan.FromMinutes(1);
        await using var services = new ServiceCollection()
            .AddMetrics()
            .AddScoped<OrganizationContext>()
            .AddScoped(_ => World.OpenContext())
            .AddScoped(provider => provider.GetRequiredService<OrganizationContext>().Require().Id == World.World.A.Id
                ? throw new InvalidOperationException("The database is down")
                : Orphans(provider.GetRequiredService<OrganizationDbContext>()))
            .BuildServiceProvider();
        var factory = services.GetRequiredService<IMeterFactory>();
        var counted = new List<(long Count, string? Kind)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, factory) && instrument.Name == "odc.files.orphans")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, count, tags, _) => counted.Add((count, (string?)tags[0].Value)));
        listener.Start();
        var scopes = new OrganizationScopes(services.GetRequiredService<IServiceScopeFactory>(), new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance);
        using var service = new SignedFileOrphanService(
            World.As(World.ToolUser).Get<OrganizationRegistry>(),
            scopes,
            new OdcMetrics(factory),
            World.Clock,
            NullLogger<SignedFileOrphanService>.Instance);

        // The tests keep both organizations in one database: B's round finds what A's could not.
        Assert.Equal(2, await service.SweepAsync(Token));

        Assert.Equal([(2L, "signed")], counted);
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
    }

    /// <summary>
    /// Sweeps the organization once, as another process does: on a connection of its own.
    /// </summary>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> SweepAsync()
    {
        await using var db = World.OpenContext();
        return await Orphans(db).SweepAsync(Token);
    }

    /// <summary>
    /// The sweep of a database.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <returns>The sweep.</returns>
    private SignedFileOrphans Orphans(OrganizationDbContext db)
    {
        var quota = new SignedFileQuota(db, Options.Create(World.Signing), World.Clock);
        return new SignedFileOrphans(db, World.Files, new SignedFileCleanup(db, quota, World.Files, NullLogger<SignedFileCleanup>.Instance), World.Clock);
    }

    /// <summary>
    /// Stores a file no row names, as a process that dies before its save does.
    /// </summary>
    /// <param name="category">The storage folder.</param>
    /// <returns>Its key.</returns>
    private async Task<string> StoreAsync(string category = SignedFileCleanup.Category)
        => (await World.Files.SaveAsync(new MemoryStream([1, 2, 3]), category, 100, Token)).StorageKey;

    /// <summary>
    /// Keeps a detached signature with its file as the user of the signing tool.
    /// </summary>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> SaveAsync()
    {
        var signature = DocumentWorld.ScriptedSignatureVerifier.File("S1");
        return World.As(World.ToolUser).SendAsync(new SaveSignedFileCommand(
            SignatureFormat.CAdES,
            SignaturePackaging.Detached,
            null,
            new FileUpload(new MemoryStream(signature), "signature.p7s", "application/octet-stream", signature.Length),
            [Upload("a.txt", "a")]));
    }
}
