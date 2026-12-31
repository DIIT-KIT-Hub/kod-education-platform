using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Web.Hosting;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The backup of the platform and what it is for (audit DB-06): a server that lost its databases and files gets them back
/// from the backups and the certificate, with the operator's commands alone. The host is one in Production, whose Data
/// Protection keys are encrypted with a certificate.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class PlatformBackupTests(OdcApplication app)
{
    /// <summary>
    /// A migration no version has.
    /// </summary>
    private const string UnknownMigration = "20200101000000_Squashed";

    [Fact]
    public async Task A_server_that_lost_everything_is_restored_from_its_backups()
    {
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        var token = TestContext.Current.CancellationToken;
        await using var lost = await OdcApplication.InProductionAsync();
        var master = lost.Services.GetRequiredService<MasterDatabase>();
        var registry = lost.Services.GetRequiredService<OrganizationRegistry>();
        var organization = Assert.Single(await registry.GetAllAsync(token));
        var files = StorageOptions.PlatformFolder(StorageOptions.RootOf(lost.Services.GetRequiredService<IOptions<StorageOptions>>().Value, lost.Services.GetRequiredService<IHostEnvironment>()));
        Directory.CreateDirectory(files);
        await using (var kept = File.Create(Path.Combine(files, "kept.bin")))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream([1, 2, 3]), kept, await lost.Services.GetRequiredService<FileKeys>().GetPlatformKeyAsync(token), "kept.bin", token);
        }

        // A file that does not read with the keys in the backup is named, and the command fails (review R5-C04).
        var stray = Path.Combine(files, "stray.bin");
        await File.WriteAllTextAsync(stray, "no encrypted file", token);
        var incomplete = await RunAsync(lost, "backup", "platform");
        Assert.Equal(1, incomplete.Code);
        Assert.Contains(stray, incomplete.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("kept.bin", incomplete.Error, StringComparison.Ordinal);
        File.Delete(stray);

        var own = await RunAsync(lost, "backup", organization.Code);

        // The backup waits for a change of the platform's key under way.
        (int Code, string Output, string Error) platform;
        await using (var rotation = await MasterLocks.TakeAsync(master.OwnerConnectionString, MasterLocks.PlatformFiles, wait: true, token))
        {
            // The folder is named by the second, and the failed backup above has its own (review R7-F03).
            lost.Clock.Advance(TimeSpan.FromSeconds(2));
            var waiting = RunAsync(lost, "backup", "platform");
            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
            Assert.False(waiting.IsCompleted);
            await rotation!.DisposeAsync();
            platform = await waiting.WaitAsync(TimeSpan.FromMinutes(2), token);
        }

        Assert.True(own.Code == 0 && platform.Code == 0, own.Error + platform.Error);
        var ownFolder = own.Output.Trim()[$"{organization.Code}: ".Length..];
        var platformFolder = platform.Output["platform: ".Length..platform.Output.IndexOf(" (it opens", StringComparison.Ordinal)];

        // Nothing is restored over a cabinet that has data.
        var refused = await RunAsync(lost, "restore", "platform", platformFolder);
        Assert.Equal(1, refused.Code);
        Assert.Contains("holds tables already", refused.Error, StringComparison.Ordinal);

        // A backup of a schema this version does not know is refused for that reason, before the master is looked at
        // (reviews R5-B01, R5-D08).
        var unknownFolder = await WriteOfUnknownSchemaAsync(lost, platformFolder);
        var unknown = await RunAsync(lost, "restore", "platform", unknownFolder);
        Assert.Equal(1, unknown.Code);
        Assert.Contains(UnknownMigration, unknown.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("holds tables already", unknown.Error, StringComparison.Ordinal);
        Assert.False(lost.Services.GetRequiredService<PlatformRestoreCompletion>().IsPending());

        // The server is lost: the databases, the roles and the files. Its background work stops first, while the services the
        // commands use live on; the host takes a service stopped alone for a failed one and would stop as a whole.
        lost.Services.GetRequiredService<IOptions<HostOptions>>().Value.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
        foreach (var service in lost.Services.GetServices<IHostedService>())
        {
            await service.StopAsync(token);
        }

        NpgsqlConnection.ClearAllPools();
        await using (var connection = new NpgsqlConnection(lost.AdministrationConnectionString))
        {
            await connection.OpenAsync(token);
            await TestDatabases.DropAsync(connection, organization.DatabaseName, token);
            await TestDatabases.DropAsync(connection, master.DatabaseName, token);
            foreach (var role in (string[])[OrganizationDatabases.AppRole(organization.DatabaseName), OrganizationDatabases.OwnerRole(organization.DatabaseName), master.ApplicationRole])
            {
                await using var drop = new NpgsqlCommand($"DROP ROLE \"{role}\"", connection);
                await drop.ExecuteNonQueryAsync(token);
            }
        }

        Directory.Delete(files, recursive: true);

        var restored = await RunAsync(lost, "restore", "platform", platformFolder);
        Assert.True(restored.Code == 0, restored.Error);
        Assert.False(lost.Services.GetRequiredService<PlatformRestoreCompletion>().IsPending());
        registry.Invalidate();
        await ForgetTypesAsync(master.ApplicationConnectionString, master.OwnerConnectionString);
        var organizationRestored = await RunAsync(lost, "restore", organization.Code, ownFolder, "--without-trail");
        Assert.True(organizationRestored.Code == 0, organizationRestored.Error);
        var databases = lost.Services.GetRequiredService<OrganizationDatabases>();
        await ForgetTypesAsync(databases.ConnectionStringOf(organization), databases.OwnerConnectionStringOf(organization));
        var migrated = await RunAsync(lost, "migrate");
        Assert.True(migrated.Code == 0, migrated.Error);

        Assert.True(File.Exists(Path.Combine(files, "kept.bin")));
        Assert.Equal(1, await lost.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.CountAsync(static e => e.Action == AuditActions.PlatformRestored, token)));
        Assert.Equal(1, await lost.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Users.CountAsync(token)));
        Assert.False(await lost.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.AnyAsync(token)));
        await using var data = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(databases.ConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
        await data.OpenAsync(token);
        await using var units = new NpgsqlCommand("SELECT count(*) FROM organization_units", data);
        Assert.Equal(1L, await units.ExecuteScalarAsync(token));
    }

    [Fact]
    public async Task A_restore_cut_off_inside_its_dump_can_still_be_run_after_a_migrate()
    {
        // Review round 13 (R5-D01): the marker is there, the platform's files are in place, the master is empty. A migrate
        // (or a server that boots) created empty tables and removed the marker, and the restore run again was refused
        // with "holds tables already" while the backup was intact.
        app.RequireServer();
        Required.SkipWhen(app.PostgresTools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        var token = TestContext.Current.CancellationToken;
        await using var lost = await OdcApplication.InProductionAsync();
        var master = lost.Services.GetRequiredService<MasterDatabase>();
        var organization = Assert.Single(await lost.Services.GetRequiredService<OrganizationRegistry>().GetAllAsync(token));
        var files = StorageOptions.PlatformFolder(StorageOptions.RootOf(lost.Services.GetRequiredService<IOptions<StorageOptions>>().Value, lost.Services.GetRequiredService<IHostEnvironment>()));
        Directory.CreateDirectory(files);
        var keys = lost.Services.GetRequiredService<FileKeys>();
        await using (var kept = File.Create(Path.Combine(files, "kept.bin")))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream([1, 2, 3]), kept, await keys.GetPlatformKeyAsync(token), "kept.bin", token);
        }

        var platform = await RunAsync(lost, "backup", "platform");
        Assert.True(platform.Code == 0, platform.Error);
        var platformFolder = platform.Output["platform: ".Length..platform.Output.IndexOf(" (it opens", StringComparison.Ordinal)];
        lost.Services.GetRequiredService<IOptions<HostOptions>>().Value.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
        foreach (var service in lost.Services.GetServices<IHostedService>())
        {
            await service.StopAsync(token);
        }

        NpgsqlConnection.ClearAllPools();
        await using (var connection = new NpgsqlConnection(lost.AdministrationConnectionString))
        {
            await connection.OpenAsync(token);
            await TestDatabases.DropAsync(connection, organization.DatabaseName, token);
            await TestDatabases.DropAsync(connection, master.DatabaseName, token);
        }

        // What a restore cut off inside pg_restore leaves: the marker written before the dump, which records no dump.
        var completion = lost.Services.GetRequiredService<PlatformRestoreCompletion>();
        await completion.WriteAsync(new PlatformRestoreMarker(Guid.CreateVersion7(), Guid.NewGuid(), DateTimeOffset.UtcNow, "00", null), token);
        keys.ForgetPlatformKeys();

        // A server that boots, or the operator's migrate: it creates the missing database and stops before its migration.
        var migrated = await RunAsync(lost, "migrate");

        Assert.True(migrated.Code == 1, $"migrate: {migrated.Code} {migrated.Output} {migrated.Error}");
        Assert.Contains("restore platform FOLDER", migrated.Error, StringComparison.Ordinal);
        Assert.True(completion.IsPending());
        Assert.False(await completion.HoldsTablesAsync(token));

        var restored = await RunAsync(lost, "restore", "platform", platformFolder);

        Assert.True(restored.Code == 0, $"migrate: {migrated.Code} {migrated.Error}\nrestore: {restored.Error}");
        Assert.False(completion.IsPending());
        Assert.True(await completion.HoldsTablesAsync(token));
    }

    [Fact]
    public async Task Without_a_certificate_no_backup_of_the_platform_is_made()
    {
        // The host of the other tests has none: such a backup could be opened nowhere else.
        app.RequireServer();

        var (code, _, error) = await RunAsync(app, "backup", "platform");

        Assert.Equal(1, code);
        Assert.Contains("DataProtection:CertificatePath", error, StringComparison.Ordinal);
    }

    /// <summary>
    /// Copies a backup of the platform and gives the copy a schema this version does not know, signed like a genuine one.
    /// </summary>
    /// <param name="cabinet">The cabinet that made it.</param>
    /// <param name="folder">The backup.</param>
    /// <returns>The copy.</returns>
    private static async Task<string> WriteOfUnknownSchemaAsync(OdcApplication cabinet, string folder)
    {
        var token = TestContext.Current.CancellationToken;
        var copy = folder + "-unknown";
        Directory.CreateDirectory(copy);
        foreach (var part in (string[])[OrganizationBackups.DumpFile, OrganizationBackups.FilesFile])
        {
            File.Copy(Path.Combine(folder, part), Path.Combine(copy, part));
        }

        var manifest = JsonSerializer.Deserialize<PlatformBackupManifest>(await File.ReadAllTextAsync(Path.Combine(folder, OrganizationBackups.ManifestFile), token), BackupFolder.Json)!;
        var certificates = KeyProtectionCertificates.Load(cabinet.Services.GetRequiredService<IConfiguration>(), cabinet.Services.GetRequiredService<IHostEnvironment>());
        await PlatformBackups.WriteManifestAsync(copy, manifest with { SchemaVersion = UnknownMigration }, certificates.Current!, token);
        return copy;
    }

    /// <summary>
    /// Forgets what this process knew of the types of databases created again: their extension types have new identifiers,
    /// and the operator runs every command as a process of its own.
    /// </summary>
    /// <param name="connectionStrings">The connections to the databases.</param>
    /// <returns>A task.</returns>
    private static async Task ForgetTypesAsync(params string[] connectionStrings)
    {
        foreach (var connectionString in connectionStrings)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await connection.ReloadTypesAsync(TestContext.Current.CancellationToken);
        }

        NpgsqlConnection.ClearAllPools();
    }

    /// <summary>
    /// Runs an operator's command on the services of a cabinet.
    /// </summary>
    /// <param name="cabinet">The cabinet.</param>
    /// <param name="command">The command and its arguments.</param>
    /// <returns>The exit code and what went to the output and the error stream.</returns>
    private static async Task<(int Code, string Output, string Error)> RunAsync(OdcApplication cabinet, params string[] command)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await OperatorCommands.RunAsync(cabinet.Services, command, output, error, TestContext.Current.CancellationToken);
        return (code, output.ToString(), error.ToString());
    }
}
