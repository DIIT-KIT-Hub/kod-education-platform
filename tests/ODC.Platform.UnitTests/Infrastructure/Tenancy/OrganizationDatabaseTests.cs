using System.IO.Compression;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Npgsql;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The rules of an organization's databases that need no PostgreSQL: the states an organization passes through (deletion
/// only when suspended, a restore only into a suspended one, the two phases of a password rotation), the role statements
/// a non-superuser may run, the organizations marked unavailable at a start, the administration connection and the check
/// of a whole backup before a restore (the real roles, restore and privileges: <c>OrganizationLifecycleTests</c> of the
/// integration tests).
/// </summary>
public sealed class OrganizationDatabaseTests
{
    [Fact]
    public void Migrations_a_newer_version_applied_are_found_in_their_order()
    {
        string[] known = ["20261206000000_InitialCreate", "20261207000000_TaxNumber"];

        Assert.Empty(KnownMigrations.Unknown([], known));
        Assert.Empty(KnownMigrations.Unknown(["20261206000000_InitialCreate"], known));
        Assert.Equal(
            ["20261208000000_Later", "20261209000000_Latest"],
            KnownMigrations.Unknown(["20261206000000_InitialCreate", "20261207000000_TaxNumber", "20261208000000_Later", "20261209000000_Latest"], known));
    }

    [Fact]
    public void A_backup_of_a_schema_this_version_does_not_know_is_refused_with_both_causes()
    {
        string[] known = ["20261224000000_InitialCreate", "20261225000000_Later"];

        KnownMigrations.EnsureRestorable(null, known, "FUND");
        KnownMigrations.EnsureRestorable("20261224000000_InitialCreate", known, "FUND");

        var refused = Assert.Throws<InvalidOperationException>(() => KnownMigrations.EnsureRestorable("20261206000000_Squashed", known, "FUND"));
        Assert.Contains("20261206000000_Squashed", refused.Message, StringComparison.Ordinal);
        Assert.Contains("newer version", refused.Message, StringComparison.Ordinal);
        Assert.Contains("«Бази, створені до зведення»", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_suspended_organization_is_deleted()
    {
        var active = New();
        var due = DateTimeOffset.UnixEpoch.AddDays(7);
        Assert.Throws<DomainException>(() => active.BeginDeletion("ticket", due));
        Assert.Throws<DomainException>(active.CancelDeletion);

        active.Suspend();
        active.BeginDeletion("ticket", due);
        Assert.Equal((OrganizationState.Deleting, "ticket", (DateTimeOffset?)due), (active.State, active.DeletionTicket, active.DeleteAfter));
        Assert.Throws<DomainException>(() => active.BeginDeletion("ticket", due));

        // Taken back: suspended as before, nothing of the decision left.
        active.CancelDeletion();
        Assert.Equal((OrganizationState.Suspended, (string?)null, (DateTimeOffset?)null), (active.State, active.DeletionTicket, active.DeleteAfter));
        Assert.Throws<InvalidOperationException>(() => active.DecideDeletion("ticket", due));

        var creating = New();
        creating.BeginCreation("owner", "app", "key");
        Assert.Throws<DomainException>(() => creating.BeginDeletion("ticket", due));
        Assert.Equal(OrganizationState.Creating, creating.State);
    }

    [Fact]
    public void Missing_passwords_are_an_error_and_never_make_requests_connect_as_the_masters_owner()
    {
        // Audit DB-01: UPDATE organizations SET owner_password = NULL, app_password = NULL turned an organization's
        // requests into requests of the master's owner.
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        OrganizationDatabases Databases(OrganizationOptions options) => new("Host=db.invalid;Database=odc;Username=odc;Password=master-secret", secrets, Options.Create(options));
        var emptied = New();
        var databases = Databases(new OrganizationOptions());

        var refused = Assert.Throws<OrganizationUnavailableException>(() => databases.ConnectionStringOf(emptied));
        Assert.Contains("Organizations:DatabasesWithoutRoles", refused.Message, StringComparison.Ordinal);
        Assert.Throws<OrganizationUnavailableException>(() => databases.OwnerConnectionStringOf(emptied));

        // Only a database the operator's settings name, or a server without separate roles, works as the owner.
        var named = new OrganizationOptions();
        named.DatabasesWithoutRoles.Add(emptied.DatabaseName);
        Assert.False(Databases(named).HasRoles(emptied));
        var asOwner = new NpgsqlConnectionStringBuilder(Databases(named).ConnectionStringOf(emptied));
        Assert.Equal(("odc", "odc-org"), (asOwner.Username, asOwner.ApplicationName));
        Assert.False(Databases(new OrganizationOptions { SeparateRoles = false }).HasRoles(emptied));

        // One password of two is nobody's setting.
        var half = New();
        half.BeginCreation("owner", null, "key");
        Assert.Throws<OrganizationUnavailableException>(() => Databases(named).HasRoles(half));
        Assert.Throws<OrganizationUnavailableException>(() => Databases(new OrganizationOptions { SeparateRoles = false }).HasRoles(half));
    }

    [Fact]
    public void Only_a_database_named_as_an_organizations_of_this_cabinet_is_dropped()
    {
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var databases = new OrganizationDatabases("Host=db.invalid;Database=odc;Username=odc;Password=x", secrets, Options.Create(new OrganizationOptions()));

        Assert.True(databases.IsOrganizationDatabase(databases.NameFor("FUND")));
        Assert.True(databases.IsOrganizationDatabase(databases.NameFor("FUND") + OrganizationDatabaseAdmin.RestoreSuffix));
        Assert.True(databases.IsOrganizationDatabase(databases.NameFor("FUND") + OrganizationDatabaseAdmin.PreviousSuffix));
        foreach (var other in (string[])["odc", "postgres", "odc_org_", "odc_app", "other_org_fund", "ODC_org_fund"])
        {
            Assert.False(databases.IsOrganizationDatabase(other));
        }
    }

    [Fact]
    public void The_databases_of_a_restore_have_names_no_code_gives()
    {
        // Review TEN-N1: the database of FUND-OLD was the one a restore or the deletion of FUND dropped.
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var databases = new OrganizationDatabases("Host=db.invalid;Database=odc;Username=odc;Password=x", secrets, Options.Create(new OrganizationOptions()));
        string[] codes = ["FUND", "FUND-OLD", "FUND_OLD", "FUND-RST", "FUND_RST", "FUND$RST", "FUND$OLD", new('X', 80)];

        foreach (var name in codes.Select(databases.NameFor))
        {
            Assert.DoesNotContain('$', name);
            foreach (var suffix in new[] { OrganizationDatabaseAdmin.RestoreSuffix, OrganizationDatabaseAdmin.PreviousSuffix })
            {
                Assert.StartsWith("$", suffix, StringComparison.Ordinal);
                Assert.True((name + suffix).Length <= 63, "PostgreSQL would cut the name");
            }
        }
    }

    [Theory]
    [InlineData("FUND", true)]
    [InlineData("1C", true)]
    [InlineData("PLATFORM-2", true)]
    [InlineData("PLATFORM", false)]
    [InlineData("Platform", false)]
    [InlineData("SHOW", false)]
    [InlineData("ACCEPT", false)]
    [InlineData("--ALL", false)]
    [InlineData("-X", false)]
    [InlineData("_X", false)]
    public void The_words_the_commands_read_specially_are_no_codes(string code, bool allowed)
        => Assert.Equal(allowed, OrganizationCodes.RefusalOf(code) is null);

    [Fact]
    public void A_decision_to_delete_is_read_only_for_its_organization_and_database()
    {
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var (decidedAt, due) = (DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(7));
        var organization = New();
        organization.Suspend();
        Assert.Null(secrets.ReadDeletion(organization));
        organization.BeginDeletion(secrets.SealDeletion(organization, decidedAt, due), due);

        var decision = secrets.ReadDeletion(organization);
        Assert.Equal(new DeletionDecision(organization.Id, organization.DatabaseName, decidedAt, due), decision);
        Assert.False(decision!.AtOnce());
        Assert.True((decision with { Due = decidedAt }).AtOnce());

        // Another cabinet's keys, another organization, a changed text.
        Assert.Null(new OrganizationSecrets(new EphemeralDataProtectionProvider()).ReadDeletion(organization));
        organization.DecideDeletion(secrets.SealDeletion(new Organization(Guid.NewGuid(), "Y", "Y", organization.DatabaseName), decidedAt, due), due);
        Assert.Null(secrets.ReadDeletion(organization));
        organization.DecideDeletion("changed", due);
        Assert.Null(secrets.ReadDeletion(organization));
    }

    [Fact]
    public void The_size_of_an_active_organizations_database_is_read_as_its_application_role()
    {
        // Review R4-X07: a page of the administration needs the owner's password only for an organization that does not
        // work (its application role may not sign in).
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var databases = new OrganizationDatabases("Host=db.invalid;Database=odc;Username=odc;Password=master-secret", secrets, Options.Create(new OrganizationOptions()));
        var organization = New();
        organization.BeginCreation(secrets.ProtectPassword(organization.Id, "owner-secret"), secrets.ProtectPassword(organization.Id, "app-secret"), "key");
        organization.Activate();
        var sizes = new DatabaseSizes(databases);

        // The very text of the requests' connections, so their pool serves it.
        Assert.Equal(databases.ConnectionStringOf(organization), sizes.ConnectionStringOf(organization));
        Assert.Equal(OrganizationDatabases.AppRole(organization.DatabaseName), new NpgsqlConnectionStringBuilder(sizes.ConnectionStringOf(organization)).Username);

        organization.Suspend();
        Assert.Equal(OrganizationDatabases.OwnerRole(organization.DatabaseName), new NpgsqlConnectionStringBuilder(sizes.ConnectionStringOf(organization)).Username);
    }

    [Fact]
    public void What_is_kept_of_a_failed_deletion_holds_no_secret_and_fits_its_column()
    {
        // Review R5-V05: the card of the organization shows it to the administrators of the platform.
        Assert.Equal(
            "InvalidOperationException: Host=db;Username=odc;Password=***;Database=odc refused",
            DeletionFailure.Describe(new InvalidOperationException("Host=db;Username=odc;Password=top-secret;Database=odc refused")));
        Assert.Equal(
            "InvalidOperationException: pwd=***; then password=***; secret=***",
            DeletionFailure.Describe(new InvalidOperationException("pwd = 'a b;c'; then password=\"x;y\"; secret=z")));
        Assert.Equal(
            "InvalidOperationException: ALTER ROLE a PASSWORD=*** at postgresql://***@db/odc",
            DeletionFailure.Describe(new InvalidOperationException("ALTER ROLE a PASSWORD 'SCRAM-SHA-256$4096:x'\nat postgresql://odc:top-secret@db/odc")));

        var late = DeletionFailure.Describe(new InvalidOperationException(new string('x', 460) + " Password=" + new string('s', 100)));
        Assert.DoesNotContain("sss", late, StringComparison.Ordinal);
        var longest = DeletionFailure.Describe(new InvalidOperationException(new string('x', 5000)));
        Assert.Equal(Organization.DeletionErrorMaxLength, longest.Length);
        Assert.EndsWith("…", longest, StringComparison.Ordinal);
    }

    [Fact]
    public void A_backup_is_restored_only_into_a_suspended_organization()
    {
        var organization = New();
        Assert.Throws<DomainException>(organization.EnsureRestorable);

        organization.Suspend();
        organization.EnsureRestorable();
    }

    [Fact]
    public void A_password_rotation_stores_the_new_passwords_before_they_become_current()
    {
        var organization = New();
        organization.BeginCreation("owner-1", "app-1", "key");
        organization.Activate();

        organization.BeginPasswordChange("owner-2", "app-2");
        Assert.Equal(("owner-1", "app-1"), (organization.OwnerPassword, organization.AppPassword));
        Assert.Equal(("owner-2", "app-2"), (organization.PendingOwnerPassword, organization.PendingAppPassword));
        Assert.Throws<DomainException>(() => organization.BeginPasswordChange("owner-3", "app-3"));

        organization.CompletePasswordChange();
        Assert.Equal(("owner-2", "app-2"), (organization.OwnerPassword, organization.AppPassword));
        Assert.Null(organization.PendingOwnerPassword);
        Assert.Throws<InvalidOperationException>(organization.CompletePasswordChange);

        organization.BeginPasswordChange("owner-3", "app-3");
        organization.AbandonPasswordChange();
        Assert.Equal(("owner-2", "app-2"), (organization.OwnerPassword, organization.AppPassword));
        Assert.Null(organization.PendingAppPassword);
    }

    [Fact]
    public void Passwords_are_not_rotated_while_an_organization_is_created_or_deleted()
    {
        var organization = New();
        organization.BeginCreation("owner", "app", "key");

        Assert.Throws<DomainException>(() => organization.BeginPasswordChange("owner-2", "app-2"));
    }

    [Fact]
    public void Role_statements_set_only_what_a_non_superuser_may_set()
    {
        var created = OrganizationDatabaseAdmin.RoleStatement("odc_org_x_app", exists: false, login: true, 12, "SCRAM-SHA-256$4096:verifier");
        var altered = OrganizationDatabaseAdmin.RoleStatement("odc_org_x_app", exists: true, login: false, 12, null);

        Assert.Equal("CREATE ROLE \"odc_org_x_app\" WITH LOGIN CONNECTION LIMIT 12 PASSWORD 'SCRAM-SHA-256$4096:verifier'", created);
        Assert.Equal("ALTER ROLE \"odc_org_x_app\" WITH NOLOGIN CONNECTION LIMIT 12", altered);
        foreach (var attribute in (string[])["SUPERUSER", "CREATEDB", "CREATEROLE", "REPLICATION", "BYPASSRLS"])
        {
            Assert.DoesNotContain(attribute, created + altered, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Role_statements_quote_the_role_and_the_verifier()
    {
        var statement = OrganizationDatabaseAdmin.RoleStatement("a\"b", exists: false, login: true, 4, "x'y");

        Assert.Equal("CREATE ROLE \"a\"\"b\" WITH LOGIN CONNECTION LIMIT 4 PASSWORD 'x''y'", statement);
    }

    [Fact]
    public void The_application_role_admits_the_pools_of_every_server_and_an_operator_command()
    {
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());

        // The pools of every server and of one operator command, and two more (review R5-V09).
        Assert.Equal((10 * 2) + 2, new OrganizationDatabases("Host=db;Database=odc", secrets, Options.Create(new OrganizationOptions())).AppConnectionLimit);
        Assert.Equal((20 * 4) + 2, new OrganizationDatabases("Host=db;Database=odc", secrets, Options.Create(new OrganizationOptions { MaxPoolSize = 20, Servers = 3 })).AppConnectionLimit);

        // A worker opens the databases like a server: every process counts, not only those that answer requests.
        Assert.Equal((20 * 5) + 2, new OrganizationDatabases("Host=db;Database=odc", secrets, Options.Create(new OrganizationOptions { MaxPoolSize = 20, Servers = 3, Processes = 4 })).AppConnectionLimit);
    }

    [Theory]
    [InlineData(1, null, false, false)]
    [InlineData(2, null, false, true)]
    [InlineData(1, 2, false, true)]
    [InlineData(1, 2, true, false)]
    public void The_backups_of_several_processes_need_shared_storage(int servers, int? processes, bool shared, bool warned)
    {
        var options = new OrganizationOptions { Servers = servers, Processes = processes, BackupRootShared = shared };

        Assert.Equal(processes ?? servers, options.ProcessCount());
        Assert.Equal(warned, options.IsBackupRootUnshared());
    }

    [Fact]
    public void Every_start_names_why_organizations_databases_run_as_the_masters_owner()
    {
        // Review R2-X03: the setting off, or organizations created while it was (a repair never gives them roles).
        Assert.Null(new OrganizationOptions().SharedRolesReason(0));
        Assert.Equal("2 organizations were created while Organizations:SeparateRoles was false", new OrganizationOptions().SharedRolesReason(2));
        Assert.Equal("Organizations:SeparateRoles is false", new OrganizationOptions { SeparateRoles = false }.SharedRolesReason(0));
        Assert.Equal("Organizations:SeparateRoles is false", new OrganizationOptions { SeparateRoles = false }.SharedRolesReason(3));
    }

    [Fact]
    public void An_organization_whose_preparation_failed_is_not_ready_until_it_is_prepared()
    {
        var schema = new OrganizationSchema();
        var organization = New();
        organization.Migrated(schema.Latest, DateTimeOffset.UnixEpoch);
        Assert.True(schema.IsReady(organization));

        schema.Failed(organization.Id);
        Assert.False(schema.IsCurrent(organization));
        Assert.False(schema.IsReady(organization));

        schema.Prepared(organization.Id);
        Assert.True(schema.IsReady(organization));
    }

    [Fact]
    public void An_organization_whose_preparation_was_put_off_is_unavailable_and_waits_for_the_background_work()
    {
        // Review R4-Y04 = R5-Y03: a start that met a held lifecycle lock puts the organization off instead of waiting.
        var schema = new OrganizationSchema();
        var organization = New();
        organization.Migrated(schema.Latest, DateTimeOffset.UnixEpoch);

        schema.Deferred(organization.Id);
        Assert.False(schema.IsReady(organization));
        Assert.Equal([organization.Id], schema.GetDeferredOrganizations());

        // Prepared later: available, nothing waits.
        schema.Prepared(organization.Id);
        Assert.True(schema.IsReady(organization));
        Assert.Empty(schema.GetDeferredOrganizations());

        // A preparation that then fails is a failure: unavailable, no longer put off, and looked at again as a failed one.
        schema.Deferred(organization.Id);
        Assert.Empty(schema.GetFailedOrganizations());
        schema.Failed(organization.Id);
        Assert.False(schema.IsReady(organization));
        Assert.Empty(schema.GetDeferredOrganizations());
        Assert.Equal([organization.Id], schema.GetFailedOrganizations());
    }

    [Fact]
    public void Databases_and_roles_are_administered_with_their_own_account_when_one_is_configured()
    {
        var secrets = new OrganizationSecrets(new EphemeralDataProtectionProvider());
        var options = Options.Create(new OrganizationOptions());
        var shared = new OrganizationDatabases("Host=db;Database=odc;Username=odc;Password=app", secrets, options);
        var separate = new OrganizationDatabases("Host=db;Database=odc;Username=odc;Password=app", secrets, options, "Host=db;Database=postgres;Username=provisioner;Password=admin");

        Assert.False(shared.SeparateAdministration);
        Assert.Equal("odc", new NpgsqlConnectionStringBuilder(shared.AdministrationConnectionString()).Username);
        Assert.True(separate.SeparateAdministration);
        var administration = new NpgsqlConnectionStringBuilder(separate.AdministrationConnectionString());
        Assert.Equal(("provisioner", "postgres"), (administration.Username, administration.Database));
        Assert.Equal("odc_org_x", new NpgsqlConnectionStringBuilder(separate.AdministrationConnectionString("odc_org_x")).Database);
        Assert.Equal(TimeSpan.FromMinutes(10), separate.MigrationTimeout);
    }

    [Fact]
    public async Task A_whole_backup_passes_the_check_before_a_restore()
    {
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var organization = Guid.CreateVersion7();
        var written = await WriteBackupAsync(folder.Path, organization, key, "orders/a.bin");

        await using var backup = await OpenAsync(folder.Path, organization, EncryptedFile.NewKey(), key);

        Assert.Equal(written.BackupId, backup.Manifest.BackupId);
        Assert.Equal(key, backup.Keys.Current);
        await using var dump = backup.OpenDump();
        Assert.Equal(200_000, await LengthAsync(dump));
    }

    [Fact]
    public async Task A_cut_dump_or_another_key_fails_the_check()
    {
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var organization = Guid.CreateVersion7();
        await WriteBackupAsync(folder.Path, organization, key, "orders/a.bin");

        await AssertRefusedAsync("does not carry the seal", folder.Path, organization, EncryptedFile.NewKey());
        await AssertRefusedAsync("is of the organization TEST", folder.Path, Guid.CreateVersion7(), key);

        await using (var dump = new FileStream(System.IO.Path.Combine(folder.Path, OrganizationBackups.DumpFile), FileMode.Open))
        {
            dump.SetLength(dump.Length - 20);
        }

        await AssertRefusedAsync("is not the file this backup was written with", folder.Path, organization, key);
    }

    [Fact]
    public async Task Parts_of_two_backups_of_one_organization_make_no_backup()
    {
        // Audit DB-10: every part was encrypted with the same key and named nothing of its backup, so an old dump beside
        // new files, or files with one taken out, looked like a whole backup.
        using var first = new TemporaryFolder();
        using var second = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var organization = Guid.CreateVersion7();
        await WriteBackupAsync(first.Path, organization, key, "orders/a.bin");
        var newer = await WriteBackupAsync(second.Path, organization, key, "orders/b.bin");
        void Take(string file) => File.Copy(System.IO.Path.Combine(first.Path, file), System.IO.Path.Combine(second.Path, file), overwrite: true);
        void Return(string file, byte[] content) => File.WriteAllBytes(System.IO.Path.Combine(second.Path, file), content);

        foreach (var part in (string[])[OrganizationBackups.DumpFile, OrganizationBackups.FilesFile])
        {
            var own = await File.ReadAllBytesAsync(System.IO.Path.Combine(second.Path, part), TestContext.Current.CancellationToken);
            Take(part);
            await AssertRefusedAsync($"{part} is not the file this backup was written with", second.Path, organization, key);
            Return(part, own);
        }

        // Nor does the manifest of one go with the seal of the other, and the dump itself names its backup: with the lists
        // rewritten by somebody who holds the key it would still not open.
        var seal = await File.ReadAllBytesAsync(System.IO.Path.Combine(second.Path, OrganizationBackups.SealFile), TestContext.Current.CancellationToken);
        Take(OrganizationBackups.SealFile);
        await AssertRefusedAsync("does not carry the seal", second.Path, organization, key);
        Return(OrganizationBackups.SealFile, seal);
        await (await OpenAsync(second.Path, organization, key)).DisposeAsync();
        Take(OrganizationBackups.DumpFile);
        await Assert.ThrowsAnyAsync<System.Security.Cryptography.CryptographicException>(() => BackupFolder.CheckDumpAsync(second.Path, key, newer.BackupId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_file_taken_out_or_a_changed_manifest_is_refused()
    {
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var organization = Guid.CreateVersion7();
        await WriteBackupAsync(folder.Path, organization, key, "orders/a.bin");
        var files = System.IO.Path.Combine(folder.Path, OrganizationBackups.FilesFile);
        var whole = await File.ReadAllBytesAsync(files, TestContext.Current.CancellationToken);
        await using (var archive = await ZipFile.OpenAsync(files, ZipArchiveMode.Update, TestContext.Current.CancellationToken))
        {
            archive.GetEntry("orders/a.bin")!.Delete();
        }

        await AssertRefusedAsync("is not the file this backup was written with", folder.Path, organization, key);
        await File.WriteAllBytesAsync(files, whole, TestContext.Current.CancellationToken);

        var manifest = System.IO.Path.Combine(folder.Path, OrganizationBackups.ManifestFile);
        var text = await File.ReadAllTextAsync(manifest, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(manifest, text.Replace("2026-12-22", "2026-12-23", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        await AssertRefusedAsync("does not carry the seal", folder.Path, organization, key);

        // The formats before this one held their parts together by nothing.
        await File.WriteAllTextAsync(manifest, "{\"format\":2,\"code\":\"TEST\"}", TestContext.Current.CancellationToken);
        await AssertRefusedAsync("Make a new backup", folder.Path, organization, key);
    }

    [Fact]
    public async Task A_file_that_would_land_outside_the_organization_fails_the_check()
    {
        using var folder = new TemporaryFolder();
        var key = EncryptedFile.NewKey();
        var organization = Guid.CreateVersion7();
        await WriteBackupAsync(folder.Path, organization, key, "../escape.bin");

        await AssertRefusedAsync("unsafe", folder.Path, organization, key);
    }

    /// <summary>
    /// A new active organization.
    /// </summary>
    /// <returns>The organization.</returns>
    private static Organization New() => new(Guid.CreateVersion7(), "TEST", "Тестова організація", "odc_org_test");

    /// <summary>
    /// Writes a backup of an organization as the cabinet does: a dump, a files archive with one entry, the manifest and its
    /// seal.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="key">The organization's key.</param>
    /// <param name="entry">The name of the file in the archive.</param>
    /// <returns>The manifest.</returns>
    private static async Task<BackupManifest> WriteBackupAsync(string folder, Guid organization, byte[] key, string entry)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = Guid.NewGuid();
        await using (var target = File.Create(System.IO.Path.Combine(folder, OrganizationBackups.DumpFile)))
        {
            await EncryptedFile.EncryptAsync(new MemoryStream(new byte[200_000]), target, key, BackupFolder.DumpBinding(id), cancellationToken);
        }

        await using (var zip = File.Create(System.IO.Path.Combine(folder, OrganizationBackups.FilesFile)))
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Create);
            await using var content = await archive.CreateEntry(entry).OpenAsync(cancellationToken);
            await content.WriteAsync("encrypted already"u8.ToArray(), cancellationToken);
        }

        var manifest = new BackupManifest(
            OrganizationBackups.Format,
            id,
            organization,
            "TEST",
            "Тестова організація",
            "odc_org_test",
            "20261222000000_InitialCreate",
            new DateTimeOffset(2026, 12, 22, 3, 0, 0, TimeSpan.Zero),
            null,
            null,
            [await BackupFolder.DescribeAsync(folder, OrganizationBackups.DumpFile, cancellationToken), await BackupFolder.DescribeAsync(folder, OrganizationBackups.FilesFile, cancellationToken)]);
        await OrganizationBackups.WriteManifestAsync(folder, manifest, key, cancellationToken);
        return manifest;
    }

    /// <summary>
    /// Opens a backup as a restore of the organization does.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="keys">The keys it may be sealed with.</param>
    /// <returns>The backup.</returns>
    private static Task<OpenBackup> OpenAsync(string folder, Guid organization, params byte[][] keys)
        => OpenBackup.OpenAsync(folder, organization, "OTHER", _ => keys, TestContext.Current.CancellationToken);

    /// <summary>
    /// Expects a backup to be refused.
    /// </summary>
    /// <param name="reason">A part of the reason.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="organization">The organization.</param>
    /// <param name="key">The organization's key.</param>
    /// <returns>A task.</returns>
    private static async Task AssertRefusedAsync(string reason, string folder, Guid organization, byte[] key)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => OpenAsync(folder, organization, key));
        Assert.Contains(reason, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Counts the bytes of a stream.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <returns>Their number.</returns>
    private static async Task<long> LengthAsync(Stream stream)
    {
        using var content = new MemoryStream();
        await stream.CopyToAsync(content, TestContext.Current.CancellationToken);
        return content.Length;
    }
}
