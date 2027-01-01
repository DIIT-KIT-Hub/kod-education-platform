using System.Data.Common;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;

namespace ODC.Platform.UnitTests.Infrastructure.Files;

/// <summary>
/// The mark of the cabinet that works with an object storage (<see cref="StorageClaim"/>, review round 14, R5-E01): a restore
/// on another machine with the settings of production finds an empty database there and the files of production in the bucket.
/// </summary>
public sealed class StorageClaimTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The object storage.
    /// </summary>
    private readonly FakeObjectStorage _storage = new();

    /// <summary>
    /// The object storage as the cabinets open it.
    /// </summary>
    private readonly S3BlobStore _objects;

    /// <summary>
    /// The services: the master database, which tells the identifier of its server.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// Restarts the database server as the cabinets see it.
    /// </summary>
    private readonly Restarts _restarts = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="StorageClaimTests"/> class.
    /// </summary>
    /// <param name="database">The databases.</param>
    public StorageClaimTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.RequireServer();
        _objects = _storage.Open(Path.Combine(_folder.Path, "spool"));
        _services = new ServiceCollection().AddDbContext<MasterDbContext>(options => database.UseMaster(options).AddInterceptors(_restarts)).BuildServiceProvider();
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        _services.Dispose();
        _objects.Dispose();
        _storage.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_restore_does_not_touch_the_files_of_a_cabinet_at_work()
    {
        await _objects.WriteAsync("platform/tickets/one", replace: false, static async (target, token) => await target.WriteAsync("file"u8.ToArray(), token), Token);
        Assert.True(await Cabinet("odc").RenewAsync(Token));
        var before = _storage.Objects.Keys.Order(StringComparer.Ordinal).ToList();

        var platform = await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: false, Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: true, take: false, Token));

        // The platform is restored with every server stopped, so its own cabinet at work refuses it too.
        await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc").EnsureFreeAsync(ownIsAllowed: false, take: false, Token));

        Assert.Contains("Storage:S3:Prefix", platform.Message, StringComparison.Ordinal);
        Assert.Contains("--take-storage", platform.Message, StringComparison.Ordinal);
        Assert.Equal(before, _storage.Objects.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_organization_is_restored_while_its_own_cabinet_works()
    {
        Assert.True(await Cabinet("odc").RenewAsync(Token));

        await Cabinet("odc").EnsureFreeAsync(ownIsAllowed: true, take: false, Token);
    }

    [Fact]
    public async Task A_storage_nobody_renewed_for_ten_minutes_is_free()
    {
        await Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: false, Token);
        Assert.True(await Cabinet("odc").RenewAsync(Token));

        _clock.Advance(StorageClaim.Lifetime);

        await Cabinet("odc").EnsureFreeAsync(ownIsAllowed: false, take: false, Token);
        await Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: false, Token);
        Assert.True(await Cabinet("odc_trial").RenewAsync(Token));
        Assert.False(await Cabinet("odc").RenewAsync(Token));
    }

    [Fact]
    public async Task The_operator_takes_a_storage_until_a_cabinet_at_work_says_so_again()
    {
        Assert.True(await Cabinet("odc").RenewAsync(Token));

        await Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: true, Token);
        await Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: false, Token);
        Assert.True(await Cabinet("odc").RenewAsync(Token));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc_trial").EnsureFreeAsync(ownIsAllowed: false, take: false, Token));
    }

    [Fact]
    public async Task A_mark_nobody_can_read_counts_from_the_moment_it_was_written()
    {
        await _objects.WriteAsync(StorageClaim.MarkerObject, replace: true, static async (target, token) => await target.WriteAsync(Encoding.UTF8.GetBytes("{ cut"), token), Token);
        _clock.SetUtcNow((await _objects.FindAsync(StorageClaim.MarkerObject, Token))!.ModifiedAt.AddMinutes(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc").EnsureFreeAsync(ownIsAllowed: true, take: false, Token));

        _clock.Advance(StorageClaim.Lifetime);
        await Cabinet("odc").EnsureFreeAsync(ownIsAllowed: false, take: false, Token);
    }

    [Fact]
    public async Task A_folder_has_no_mark()
    {
        var folder = new FolderBlobStore(Path.Combine(_folder.Path, "files"));
        var claim = new StorageClaim(new BlobStores(folder, null), Master("odc"), _services.GetRequiredService<IServiceScopeFactory>(), _clock);

        Assert.True(await claim.RenewAsync(Token));
        await claim.EnsureFreeAsync(ownIsAllowed: false, take: false, Token);

        Assert.Null(await folder.FindAsync(StorageClaim.MarkerObject, Token));
    }

    [Fact]
    public async Task A_copy_of_the_machine_is_not_the_cabinet_it_was_copied_from()
    {
        // Review R5-F01: a snapshot of the machine has the same identifier of the server and the same name of the master.
        _clock.SetUtcNow(DateTimeOffset.UtcNow.AddMinutes(10));
        Assert.True(await Cabinet("odc").RenewAsync(Token));
        var mark = JsonNode.Parse(_storage.Objects.Single(static o => o.Key.EndsWith(StorageClaim.MarkerObject, StringComparison.Ordinal)).Value)!.AsObject();
        var started = mark.Single(static p => p.Key.Equals("serverStartedAt", StringComparison.OrdinalIgnoreCase)).Key;
        mark[started] = mark[started]!.GetValue<DateTimeOffset>().AddDays(-30);
        await _objects.WriteAsync(StorageClaim.MarkerObject, replace: true, async (target, token) => await target.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(mark), token), Token);

        Assert.False(await Cabinet("odc").RenewAsync(Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Cabinet("odc").EnsureFreeAsync(ownIsAllowed: true, take: false, Token));

        // Nobody renews it any more: the copy is alone.
        _clock.Advance(StorageClaim.Lifetime);
        Assert.True(await Cabinet("odc").RenewAsync(Token));
    }

    [Fact]
    public async Task A_copy_that_starts_with_its_database_leaves_the_storage_to_the_cabinet_at_work_r16_01()
    {
        // A snapshot of the machine boots: the database and the cabinet start together, so the mark at hand is older than both.
        var working = Cabinet("odc");
        Assert.True(await working.RenewAsync(Token));
        _clock.Advance(TimeSpan.FromSeconds(40));
        _restarts.After = TimeSpan.FromDays(30);
        var copy = Cabinet("odc");

        Assert.Equal(StorageHolder.Unclear, await copy.ClaimAsync(Token));
        Assert.False(await copy.RenewAsync(Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => copy.EnsureFreeAsync(ownIsAllowed: true, take: false, Token));

        // The cabinet at work finds its own mark as it left it and renews it: the copy sees whose it is.
        _restarts.After = TimeSpan.Zero;
        _clock.Advance(StorageClaim.Renewal);
        Assert.Equal(StorageHolder.Own, await working.ClaimAsync(Token));
        _restarts.After = TimeSpan.FromDays(30);
        Assert.Equal(StorageHolder.Foreign, await copy.ClaimAsync(Token));
    }

    [Fact]
    public async Task A_cabinet_that_was_restarted_with_its_database_waits_until_nobody_renews_the_mark()
    {
        Assert.True(await Cabinet("odc").RenewAsync(Token));
        _restarts.After = TimeSpan.FromMinutes(1);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var restarted = Cabinet("odc");

        for (var waited = TimeSpan.FromMinutes(1); waited < StorageClaim.Lifetime; waited += StorageClaim.Renewal)
        {
            Assert.Equal(StorageHolder.Unclear, await restarted.ClaimAsync(Token));
            _clock.Advance(StorageClaim.Renewal);
        }

        Assert.Equal(StorageHolder.Own, await restarted.ClaimAsync(Token));
        Assert.True(await Cabinet("odc").RenewAsync(Token));
    }

    [Fact]
    public async Task A_cabinet_at_work_knows_its_own_mark_after_a_restart_of_the_database_alone()
    {
        var cabinet = Cabinet("odc");
        Assert.True(await cabinet.RenewAsync(Token));

        _restarts.After = TimeSpan.FromMinutes(1);
        _clock.Advance(StorageClaim.Renewal);

        Assert.Equal(StorageHolder.Own, await cabinet.ClaimAsync(Token));

        // The mark names the new start now, so every other process of this cabinet takes it for its own.
        Assert.Equal(StorageHolder.Own, await Cabinet("odc").ClaimAsync(Token));
    }

    /// <summary>
    /// The settings of a master database.
    /// </summary>
    /// <param name="database">Its name.</param>
    /// <returns>The settings.</returns>
    private static MasterDatabase Master(string database)
        => new($"Host=localhost;Username=odc;Database={database}", new DatabaseOptions { SeparateRole = false });

    /// <summary>
    /// The mark as a cabinet with a master of this name sees it: its installation is another one than that of another name.
    /// </summary>
    /// <param name="database">The name of the master.</param>
    /// <returns>The mark.</returns>
    private StorageClaim Cabinet(string database)
        => new(new BlobStores(new FolderBlobStore(Path.Combine(_folder.Path, "files")), _objects), Master(database), _services.GetRequiredService<IServiceScopeFactory>(), _clock);

    /// <summary>
    /// Has the database server tell a later start than its real one.
    /// </summary>
    private sealed class Restarts : DbCommandInterceptor
    {
        /// <summary>
        /// Gets or sets how long after its real start the server started as it says.
        /// </summary>
        public TimeSpan After { get; set; }

        /// <inheritdoc />
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            command.CommandText = command.CommandText.Replace(
                "pg_postmaster_start_time()",
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"(pg_postmaster_start_time() + interval '{(long)After.TotalSeconds} seconds')"),
                StringComparison.Ordinal);
            return ValueTask.FromResult(result);
        }
    }
}
