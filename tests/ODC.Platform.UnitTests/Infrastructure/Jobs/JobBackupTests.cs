using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// A backup of an organization holds neither the jobs nor their files, so nothing ordered before it is done after a
/// restore and no prepared list of people comes back (the packing of the files of either store:
/// <see cref="Files.ObjectStorageTests"/>).
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class JobBackupTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task The_dump_of_an_organization_holds_the_table_of_the_jobs_and_none_of_its_rows()
    {
        var tools = FindPostgresTools();
        Required.SkipWhen(tools is null, "pg_dump and pg_restore were not found: set ODC_TEST_PG_TOOLS.");
        database.Reset();
        using (var people = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions))
        {
            people.Db.Add(new BackgroundJob(Guid.CreateVersion7(), JobDirection.Export, JobWorld.Kind, 1, people.HrA.Id, "uk", "xlsx", null, "parameters", "seal", DateTimeOffset.UtcNow));
            await people.Db.SaveChangesAsync(Token);
        }

        await using var services = Build(tools!);
        var keys = services.GetRequiredService<FileKeys>();
        var organization = new Organization(Guid.CreateVersion7(), "FUND", "Фонд", new NpgsqlConnectionStringBuilder(ConnectionOf(new OrganizationDbContext(database.OrganizationOptions))).Database!);
        organization.BeginCreation(null, null, keys.NewFor(organization.Id));
        organization.Activate();

        var backup = await services.GetRequiredService<OrganizationBackups>().BackupAsync(organization, scheduled: false, held: null, Token);

        var content = await ListAsync(tools!, await DecryptAsync(backup, keys.Of(organization)));
        Assert.Contains("TABLE DATA public members ", content, StringComparison.Ordinal);
        Assert.Contains("TABLE public background_jobs ", content, StringComparison.Ordinal);
        Assert.DoesNotContain("TABLE DATA public background_jobs ", content, StringComparison.Ordinal);
    }

    /// <summary>
    /// Finds the folder of PostgreSQL's programs, as the integration tests do.
    /// </summary>
    /// <returns>The folder, or null when there is none.</returns>
    private static string? FindPostgresTools()
    {
        if (Environment.GetEnvironmentVariable("ODC_TEST_PG_TOOLS") is { Length: > 0 } configured)
        {
            return configured;
        }

        var installed = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL")
            : "/usr/lib/postgresql";
        return Directory.Exists(installed)
            ? Directory.EnumerateDirectories(installed)
                .OrderByDescending(static d => int.TryParse(Path.GetFileName(d), CultureInfo.InvariantCulture, out var version) ? version : 0)
                .Select(static d => Path.Combine(d, "bin"))
                .FirstOrDefault(static d => File.Exists(Path.Combine(d, NameOf("pg_dump"))))
            : null;
    }

    /// <summary>
    /// Gets the file name of a program.
    /// </summary>
    /// <param name="tool">The program.</param>
    /// <returns>The name on this system.</returns>
    private static string NameOf(string tool) => OperatingSystem.IsWindows() ? tool + ".exe" : tool;

    /// <summary>
    /// Reads the connection string of a context, which is disposed of.
    /// </summary>
    /// <param name="context">The context.</param>
    /// <returns>The connection string.</returns>
    private static string ConnectionOf(DbContext context)
    {
        using (context)
        {
            return context.Database.GetConnectionString()!;
        }
    }

    /// <summary>
    /// Lists what a dump holds.
    /// </summary>
    /// <param name="tools">The folder of the programs.</param>
    /// <param name="dump">The file of the dump.</param>
    /// <returns>The list of <c>pg_restore</c>.</returns>
    private static async Task<string> ListAsync(string tools, string dump)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(tools, NameOf("pg_restore")), ["--list", dump]) { RedirectStandardOutput = true, UseShellExecute = false })!;
        var content = await process.StandardOutput.ReadToEndAsync(Token);
        await process.WaitForExitAsync(Token);
        Assert.Equal(0, process.ExitCode);
        return content;
    }

    /// <summary>
    /// Decrypts the dump of a backup into a file of the test.
    /// </summary>
    /// <param name="backup">The folder of the backup.</param>
    /// <param name="key">The key of the organization.</param>
    /// <returns>The path of the file.</returns>
    private async Task<string> DecryptAsync(string backup, byte[] key)
    {
        var manifest = JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllBytesAsync(Path.Combine(backup, "manifest.json"), Token), BackupFolder.Json)!;
        var path = Path.Combine(_folder.Path, "opened.dump");
        await using var dump = BackupFolder.OpenDump(backup, key, manifest.BackupId);
        await using var target = File.Create(path);
        await dump.CopyToAsync(target, Token);
        return path;
    }

    /// <summary>
    /// Builds the backups over the databases of the test.
    /// </summary>
    /// <param name="tools">The folder of PostgreSQL's programs.</param>
    /// <returns>The services.</returns>
    private ServiceProvider Build(string tools)
    {
        var connection = ConnectionOf(new MasterDbContext(database.MasterOptions));
        return new ServiceCollection()
            .AddDbContext<MasterDbContext>(options => database.UseMaster(options))
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHostEnvironment>(_folder.Environment)
            .AddSingleton(Options.Create(new StorageOptions()))
            .AddSingleton(Options.Create(new OrganizationOptions { SeparateRoles = false, PostgresTools = tools }))
            .AddSingleton(Options.Create(new DatabaseOptions()))
            .AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()))
            .AddSingleton(new MasterDatabase(connection, new DatabaseOptions { SeparateRole = false }))
            .AddSingleton(provider => new OrganizationDatabases(connection, provider.GetRequiredService<OrganizationSecrets>(), provider.GetRequiredService<IOptions<OrganizationOptions>>()))
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<OrganizationDatabaseAdmin>()
            .AddSingleton<FileKeys>()
            .AddSingleton(new AuditAnchors(Path.Combine(_folder.Path, "chain")))
            .AddSingleton<AuditChainKeys>()
            .AddSingleton<PostgresTools>()
            .AddSingleton<RestoredTrails>()
            .AddSingleton<OrganizationBackups>()
            .AddSingleton(provider => new AuditArchives(
                provider.GetRequiredService<OrganizationDatabases>(),
                provider.GetRequiredService<MasterDatabase>(),
                provider.GetRequiredService<FileKeys>(),
                provider.GetRequiredService<IServiceScopeFactory>(),
                provider.GetRequiredService<IOptions<OrganizationOptions>>(),
                _folder.Environment,
                TimeProvider.System))
            .BuildServiceProvider();
    }
}
