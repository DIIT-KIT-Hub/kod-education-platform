using System.Globalization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.UnitTests.Platform.Infrastructure.Tenancy;

/// <summary>
/// The account that creates and drops the organizations' databases and roles is no superuser (only <c>CREATEDB</c> and
/// <c>CREATEROLE</c>), on a real server (reviews H7 and R5-N07). Since PostgreSQL 16 <c>CREATEROLE</c> covers only the
/// roles an account created itself, so a second administration account needs <c>GRANT … WITH ADMIN OPTION</c> on the roles
/// the first one created, and the application's refusal names exactly that grant. The CI runs the whole suite under such
/// an account too (<c>.github/workflows/ci.yml</c>).
/// </summary>
public sealed class AdministrationAccountTests
{
    /// <summary>
    /// The password of the administration accounts the tests create (they exist for the length of a test).
    /// </summary>
    private const string AccountPassword = "Administration-Test-1";

    [Fact]
    public async Task An_account_with_only_createdb_and_createrole_creates_migrates_and_drops_an_organization()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // This test opens connections of its own (another role, other databases) beside the slots of the parallel classes,
        // whose pools keep idle connections for minutes: give those back first, so the server's max_connections (100)
        // has room for this test's (53300 "too many clients" in a full run otherwise).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        var account = await setup.CreateAccountAsync(cancellationToken);
        var (organization, admin) = setup.Organization(account);

        try
        {
            await admin.CreateAsync(organization, cancellationToken);
            var migrated = await admin.MigrateAsync(organization, cancellationToken);

            Assert.Equal(OrganizationDatabaseAdmin.LatestMigration(), migrated);
            Assert.True(await setup.ScalarAsync<bool>("SELECT NOT (rolsuper OR rolcreaterole OR rolcreatedb OR rolbypassrls) FROM pg_roles WHERE rolname = @name", cancellationToken, ("name", OrganizationDatabases.AppRole(organization.DatabaseName))));
            Assert.Equal(OrganizationDatabases.OwnerRole(organization.DatabaseName), await setup.ScalarAsync<string>("SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = @name", cancellationToken, ("name", organization.DatabaseName)));
            Assert.False(await setup.ScalarAsync<bool>("SELECT rolsuper FROM pg_roles WHERE rolname = @name", cancellationToken, ("name", account)));
            Assert.True(await admin.ExistsAsync(organization, cancellationToken));
        }
        finally
        {
            await admin.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(account);
        }

        Assert.False(await setup.ScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", cancellationToken, ("name", organization.DatabaseName)));
    }

    [Fact]
    public async Task A_second_administration_account_needs_the_grant_the_refusal_names()
    {
        Required.SkipWhen(PostgresServer.Configured is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

        // This test opens connections of its own (another role, other databases) beside the slots of the parallel classes,
        // whose pools keep idle connections for minutes: give those back first, so the server's max_connections (100)
        // has room for this test's (53300 "too many clients" in a full run otherwise).
        NpgsqlConnection.ClearAllPools();
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var setup = new Setup(PostgresServer.Configured!);
        await setup.OpenAsync(cancellationToken);
        Assert.SkipWhen(await setup.ScalarAsync<int>("SELECT current_setting('server_version_num')::int", cancellationToken) < 160000, "Before PostgreSQL 16 CREATEROLE covers every role: there is no grant to reproduce.");
        var second = await setup.CreateAccountAsync(cancellationToken);

        // The first account (the one the tests are configured with) creates the roles and the database.
        var (organization, first) = setup.Organization(null);
        var (_, other) = setup.Organization(second, organization);
        var owner = OrganizationDatabases.OwnerRole(organization.DatabaseName);
        try
        {
            await first.CreateAsync(organization, cancellationToken);

            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => other.RepairAsync(organization, cancellationToken));
            Assert.Contains($"GRANT \"{owner}\" TO \"{second}\" WITH ADMIN OPTION", refusal.Message, StringComparison.Ordinal);

            // What the operator does, as the message says: the account that created the roles grants them with the admin option.
            foreach (var role in new[] { owner, OrganizationDatabases.AppRole(organization.DatabaseName) })
            {
                await setup.ExecuteAsync($"GRANT \"{role}\" TO \"{second}\" WITH ADMIN OPTION", cancellationToken);
            }

            await other.RepairAsync(organization, cancellationToken);
            await other.MigrateAsync(organization, cancellationToken);
        }
        finally
        {
            await first.DropAsync(organization, CancellationToken.None);
            await setup.DropAccountAsync(second);
        }
    }

    /// <summary>
    /// The server of the tests, a connection to it with the configured account and the accounts a test creates.
    /// </summary>
    /// <param name="configured">The connection string of the server.</param>
    private sealed class Setup(string configured) : IAsyncDisposable
    {
        /// <summary>
        /// The accounts created and not yet dropped.
        /// </summary>
        private readonly List<string> _accounts = [];

        /// <summary>
        /// The connection of the configured account to the server's <c>postgres</c> database.
        /// </summary>
        private readonly NpgsqlConnection _connection = new(new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Pooling = false, Timeout = 60 }.ConnectionString);

        /// <summary>
        /// The names given so far (a run of the same test must not meet its own leftovers).
        /// </summary>
        private readonly string _suffix = Guid.NewGuid().ToString("N")[..10];

        /// <summary>
        /// The secrets of the organizations the tests create.
        /// </summary>
        private readonly OrganizationSecrets _secrets = new(new EphemeralDataProtectionProvider());

        /// <summary>
        /// Opens the connection.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        public Task OpenAsync(CancellationToken cancellationToken) => _connection.OpenAsync(cancellationToken);

        /// <summary>
        /// Creates an account that may only create databases and roles, as the operator would for the application.
        /// </summary>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The account's name.</returns>
        public async Task<string> CreateAccountAsync(CancellationToken cancellationToken)
        {
            var name = $"odc_t_admin_{_suffix}";
            await ExecuteAsync($"CREATE ROLE \"{name}\" LOGIN NOSUPERUSER CREATEDB CREATEROLE PASSWORD '{AccountPassword}'", cancellationToken);
            _accounts.Add(name);
            return name;
        }

        /// <summary>
        /// Builds an organization (state Creating, with the passwords of its roles) and the database administration of an
        /// account.
        /// </summary>
        /// <param name="account">The administration account (null: the configured one).</param>
        /// <param name="like">An organization to administer again (null: a new one).</param>
        /// <returns>The organization and its administration.</returns>
        public (Organization Organization, OrganizationDatabaseAdmin Admin) Organization(string? account, Organization? like = null)
        {
            var id = like?.Id ?? Guid.NewGuid();
            var database = like?.DatabaseName ?? $"odc_t_{_suffix}";
            var organization = like ?? new Organization(id, "T" + _suffix, "Test " + _suffix, database);
            if (like is null)
            {
                organization.BeginCreation(_secrets.ProtectPassword(id, "owner-" + _suffix + "-Aa1"), _secrets.ProtectPassword(id, "app-" + _suffix + "-Aa1"), _secrets.ProtectFileKey(OrganizationSecrets.OwnerOf(id), new byte[32]));
            }

            // Timeout: while the whole suite runs, the server starts its connections slowly (a process each on Windows).
            var administration = new NpgsqlConnectionStringBuilder(configured) { Database = "postgres", Timeout = 60 };
            if (account is not null)
            {
                administration.Username = account;
                administration.Password = AccountPassword;
            }

            var master = new NpgsqlConnectionStringBuilder(configured) { Database = "odc_t_master", Timeout = 60 }.ConnectionString;
            var databases = new OrganizationDatabases(master, _secrets, Options.Create(new OrganizationOptions()), administration.ConnectionString);
            return (organization, new OrganizationDatabaseAdmin(databases, _secrets));
        }

        /// <summary>
        /// Runs a statement as the configured account.
        /// </summary>
        /// <param name="sql">The statement.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>A task.</returns>
        public async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(sql, _connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        /// <summary>
        /// Reads one value as the configured account.
        /// </summary>
        /// <typeparam name="T">The value's type.</typeparam>
        /// <param name="sql">The query.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <param name="parameters">Its parameters.</param>
        /// <returns>The value.</returns>
        public async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
        {
            await using var command = new NpgsqlCommand(sql, _connection);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            return (T)Convert.ChangeType((await command.ExecuteScalarAsync(cancellationToken))!, typeof(T), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Drops an account (after its organization is gone).
        /// </summary>
        /// <param name="account">The account.</param>
        /// <returns>A task.</returns>
        public async Task DropAccountAsync(string account)
        {
            await ExecuteAsync($"DROP ROLE IF EXISTS \"{account}\"", CancellationToken.None);
            _accounts.Remove(account);
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            foreach (var account in _accounts.ToList())
            {
                await DropAccountAsync(account);
            }

            await _connection.DisposeAsync();
        }
    }
}
