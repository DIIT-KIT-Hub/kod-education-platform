using System.Data;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The stored files no row of this module names are deleted a month later, those of the signing tool among them: never one of a
/// kept file, of a save under way or of anything else. One mechanism sweeps every category (<see cref="OrphanSweep"/>), so
/// what it does as such is tested here too.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class StoredFileOrphanTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_file_no_row_names_goes_after_a_month_and_the_kept_ones_and_other_folders_stay()
    {
        // A detached signature keeps two files: the signature and the signed file beside it.
        Assert.True((await SaveAsync()).IsSuccess);
        var kept = World.Files.In(SignedFileCleanup.Category);
        Assert.Equal(2, kept.Count);
        var document = await StoreAsync("documents");
        var orphan = await StoreAsync();

        World.Clock.Now += OrphanSweep.Grace;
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

        // Its process died: the space is free after the hour, the file goes after the month.
        World.Clock.Now += TimeSpan.FromMinutes(1);
        Assert.Equal(0, await SweepAsync());
        Assert.Empty(await World.Db.SignedFileReservations.AsNoTracking().ToListAsync(Token));
        Assert.Single(World.Files.Stored);

        World.Clock.Now += OrphanSweep.Grace;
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
        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        await using var other = World.OpenContext();
        await other.Database.OpenConnectionAsync(Token);
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({OrphanSweep.LockClass}, hashtext({SignedFileCleanup.Category}))", Token);

        Assert.Equal(0, await SweepAsync());
        Assert.Single(World.Files.Stored);

        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OrphanSweep.LockClass}, hashtext({SignedFileCleanup.Category}))", Token);
        Assert.Equal(1, await SweepAsync());

        // The sweep gave its lock back.
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({OrphanSweep.LockClass}, hashtext({SignedFileCleanup.Category}))", Token);
        await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({OrphanSweep.LockClass}, hashtext({SignedFileCleanup.Category}))", Token);
    }

    [Fact]
    public async Task One_sweep_deletes_a_bounded_number_and_the_next_one_goes_on()
    {
        Assert.True((await SaveAsync()).IsSuccess);
        for (var i = 0; i < OrphanSweep.MaxDeletions + 3; i++)
        {
            await StoreAsync();
        }

        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);

        Assert.Equal(OrphanSweep.MaxDeletions, await SweepAsync());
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
        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);

        Assert.Equal(2, await SweepAsync());
        Assert.Equal(stuck, Assert.Single(World.Files.Stored).Key);

        World.Files.RefusesToDelete = null;
        Assert.Equal(1, await SweepAsync());
    }

    [Fact]
    public async Task Successive_rounds_go_through_files_of_any_number()
    {
        // Kept files first and last in any order: a round that always began anew would never pass them.
        for (var i = 0; i < 3; i++)
        {
            Assert.True((await SaveAsync()).IsSuccess);
        }

        for (var i = 0; i < 4; i++)
        {
            await StoreAsync();
        }

        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        var deleted = 0;
        for (var i = 0; i < 4; i++)
        {
            deleted += await SweepAsync(maxExamined: 3);
            await using var between = World.OpenContext();
            Assert.Equal(i < 3, await between.Set<StorageSweepCursor>().AnyAsync(Token));
        }

        // Ten files, three a round: the fourth round came to the end, so the next walk begins anew.
        Assert.Equal(4, deleted);
        Assert.Equal(6, World.Files.Stored.Count);
    }

    [Fact]
    public async Task A_storage_in_trouble_ends_the_round_and_the_next_one_goes_on_behind()
    {
        for (var i = 0; i < 8; i++)
        {
            await StoreAsync();
        }

        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        var asked = 0;
        World.Files.RefusesToDelete = _ => ++asked > 0;

        Assert.Equal(0, await SweepAsync());
        Assert.Equal(5, asked);

        World.Files.RefusesToDelete = null;
        Assert.Equal(3, await SweepAsync());
        Assert.Equal(5, await SweepAsync());
    }

    [Fact]
    public async Task Every_column_of_the_module_that_holds_a_storage_key_is_asked_in_one_snapshot()
    {
        await StoreAsync();
        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        var sql = new SqlRecorder();
        await using var db = World.OpenContext(sql);

        Assert.Equal(1, await SweepAsync(db, SignedFileCleanup.Category));

        var columns = db.Model.GetEntityTypes()
            .Where(static type => type.ClrType.Namespace!.StartsWith("ODC.Modules.Documents.", StringComparison.Ordinal))
            .SelectMany(static type => type.GetTableMappings())
            .SelectMany(static mapping => mapping.Table.Columns.Select(column => (Table: mapping.Table.Name, Column: column.Name)))
            .Where(static c => c.Column.EndsWith("storage_key", StringComparison.Ordinal))
            .Distinct()
            .ToList();
        Assert.Equal(14, columns.Count);
        Assert.All(columns, column => Assert.Contains(
            sql.Executions,
            run => run.Isolation == IsolationLevel.RepeatableRead
                && run.Text.Contains($"FROM {column.Table} AS", StringComparison.Ordinal)
                && run.Text.Contains($".{column.Column} = ANY", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_files_of_documents_signatures_and_an_unfinished_destruction_stay()
    {
        var id = await CreateAsync();
        Assert.True((await SignAsync(World.SignerA, id)).IsSuccess);
        var kept = World.Files.Stored.Keys.ToList();
        Assert.NotEmpty(World.Files.In(DocumentFiles.Category));
        Assert.NotEmpty(World.Files.In(DocumentFiles.SignatureCategory));
        var orphans = new[] { await StoreAsync(DocumentFiles.Category), await StoreAsync(DocumentFiles.SignatureCategory) };

        // A file the destruction has still to delete is its own, though no document names it any more.
        var destroyed = await StoreAsync(DocumentFiles.Category);
        await using (var db = World.OpenContext())
        {
            var act = new DestructionAct(2028, 1, null, World.AuthorA.Id, World.Clock.Now);
            db.Add(act);
            await db.SaveChangesAsync(Token);
            db.Add(new DestroyedFile(act.Id, Guid.CreateVersion7(), destroyed));
            await db.SaveChangesAsync(Token);
        }

        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        await using (var db = World.OpenContext())
        {
            Assert.Equal(1, await SweepAsync(db, DocumentFiles.Category));
            Assert.Equal(1, await SweepAsync(db, DocumentFiles.SignatureCategory));
        }

        Assert.Equal(orphans.Order(StringComparer.Ordinal), World.Files.Deleted.Order(StringComparer.Ordinal));
        Assert.Equal(kept.Append(destroyed).Order(StringComparer.Ordinal), World.Files.Stored.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_organization_that_fails_or_is_being_restored_keeps_no_other_from_the_sweep()
    {
        await StoreAsync();
        await StoreAsync(DocumentFiles.Category);
        World.Clock.Now += OrphanSweep.Grace + TimeSpan.FromMinutes(1);
        using var folder = new TemporaryFolder();
        var store = new FolderBlobStore(folder.Path);
        var down = World.World.A.Id;
        await using var services = new ServiceCollection()
            .AddMetrics()
            .AddScoped<OrganizationContext>()
            .AddSingleton<IFileStorage>(World.Files)
            .AddScoped(provider => provider.GetRequiredService<OrganizationContext>().Require().Id == down
                ? throw new InvalidOperationException("The database is down")
                : World.OpenContext())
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
        var scopeFactory = services.GetRequiredService<IServiceScopeFactory>();
        using var maintenance = new MaintenanceState(scopeFactory, World.Clock, NullLogger<MaintenanceState>.Instance);
        var trails = new AuditTrails(null!, null!, null!, null!, null!, null!, null!, World.Clock, NullLogger<AuditTrails>.Instance);
        using var service = new StoredFileOrphanService(
            [new DocumentFileReferences()],
            new OrphanSweep(new OdcMetrics(factory), World.Clock, NullLogger<OrphanSweep>.Instance),
            World.As(World.ToolUser).Get<OrganizationRegistry>(),
            new OrganizationScopes(scopeFactory, new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance),
            scopeFactory,
            new BlobStores(store, null),
            new StorageClaim(new BlobStores(store, null), null!, scopeFactory, World.Clock),
            trails,
            new MaintenancePause(maintenance, Options.Create(new MaintenanceOptions()), World.Clock),
            World.Clock,
            NullLogger<StoredFileOrphanService>.Instance);

        // Review round 14 (R5-E02): a database whose trail was not verified whole since the start, or is broken, may be older
        // than its files, so none of them is judged by it.
        Assert.Equal(0, await service.SweepAsync(Token));
        Guid[] organizations = [World.World.A.Id, World.World.B.Id];
        Assert.All(organizations, id => trails.Remember(AuditChain.TrailOf(id), full: false, isWhole: true));
        Assert.Equal(0, await service.SweepAsync(Token));
        Assert.All(organizations, id => trails.Remember(AuditChain.TrailOf(id), full: true, isWhole: true));
        trails.Remember(AuditChain.TrailOf(World.World.B.Id), full: false, isWhole: false);
        Assert.Equal(0, await service.SweepAsync(Token));
        Assert.Equal(2, World.Files.Stored.Count);
        trails.Remember(AuditChain.TrailOf(World.World.B.Id), full: true, isWhole: true);

        // The tests keep both organizations in one database: while B is being restored nobody's round finds the files.
        var marker = BlobNames.RootOf(World.World.B.Id) + OrganizationBackups.RestoringSuffix;
        await store.WriteAsync(marker, replace: false, static (target, token) => target.WriteAsync(new byte[1], token).AsTask(), Token);
        Assert.Equal(0, await service.SweepAsync(Token));
        Assert.Equal(2, World.Files.Stored.Count);

        await store.DeleteAsync(marker, Token);
        Assert.Equal(2, await service.SweepAsync(Token));

        Assert.Equal([(1L, "documents"), (1L, "signed")], counted.OrderBy(static c => c.Kind, StringComparer.Ordinal));
        Assert.Empty(World.Files.Stored);
        Assert.Empty(World.Audit.Entries);
    }

    /// <summary>
    /// Sweeps the files of the signing tool once, as another process does: on a connection of its own.
    /// </summary>
    /// <param name="maxExamined">How many files the round looks at.</param>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> SweepAsync(int maxExamined = 20_000)
    {
        await using var db = World.OpenContext();
        return await SweepAsync(db, SignedFileCleanup.Category, maxExamined);
    }

    /// <summary>
    /// Sweeps a category once.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="category">The category.</param>
    /// <param name="maxExamined">How many files the round looks at.</param>
    /// <returns>How many files were deleted.</returns>
    private async Task<int> SweepAsync(OrganizationDbContext db, string category, int maxExamined = 20_000)
    {
        await using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var sweep = new OrphanSweep(new OdcMetrics(services.GetRequiredService<IMeterFactory>()), World.Clock, NullLogger<OrphanSweep>.Instance) { MaxExamined = maxExamined };
        return await sweep.RunAsync(db, StoredFileOrphanService.FilesOf(new DocumentFileReferences(), category, db, World.Files), "ORG", Token);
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
