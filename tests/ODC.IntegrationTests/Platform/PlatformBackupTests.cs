using Microsoft.EntityFrameworkCore;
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
        await File.WriteAllTextAsync(Path.Combine(files, "kept.bin"), "encrypted with the platform's key", token);

        var own = await RunAsync(lost, "backup", organization.Code);
        var platform = await RunAsync(lost, "backup", "platform");
        Assert.True(own.Code == 0 && platform.Code == 0, own.Error + platform.Error);
        var ownFolder = own.Output.Trim()[$"{organization.Code}: ".Length..];
        var platformFolder = platform.Output["platform: ".Length..platform.Output.IndexOf(" (it opens", StringComparison.Ordinal)];

        // Nothing is restored over a cabinet that has data.
        var refused = await RunAsync(lost, "restore", "platform", platformFolder);
        Assert.Equal(1, refused.Code);
        Assert.Contains("holds tables already", refused.Error, StringComparison.Ordinal);

        // The server is lost: the databases, the roles and the files (its background work stops first).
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
        registry.Invalidate();
        var organizationRestored = await RunAsync(lost, "restore", organization.Code, ownFolder, "--without-trail");
        Assert.True(organizationRestored.Code == 0, organizationRestored.Error);
        var migrated = await RunAsync(lost, "migrate");
        Assert.True(migrated.Code == 0, migrated.Error);

        Assert.True(File.Exists(Path.Combine(files, "kept.bin")));
        Assert.Equal(1, await lost.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries.CountAsync(static e => e.Action == AuditActions.PlatformRestored, token)));
        Assert.Equal(1, await lost.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().Users.CountAsync(token)));
        await using var data = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(lost.Services.GetRequiredService<OrganizationDatabases>().ConnectionStringOf(organization)) { Pooling = false }.ConnectionString);
        await data.OpenAsync(token);
        await using var units = new NpgsqlCommand("SELECT count(*) FROM organization_units", data);
        Assert.Equal(1L, await units.ExecuteScalarAsync(token));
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
