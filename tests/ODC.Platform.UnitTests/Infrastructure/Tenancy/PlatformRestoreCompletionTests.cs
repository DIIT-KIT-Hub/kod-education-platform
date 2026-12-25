using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The end of a restore of the platform on PostgreSQL (reviews R5-C02, R5-C03, R5-C06): what a master brought back from a
/// copy loses before anybody uses it, wherever the command was cut off; and the record of the erased accounts it reads.
/// </summary>
/// <param name="database">The databases.</param>
public sealed class PlatformRestoreCompletionTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// A fixed moment.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The content root of the test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The services of the test, once it asked for them.
    /// </summary>
    private ServiceProvider? _services;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the services.
    /// </summary>
    private ServiceProvider Services => _services ??= Build();

    /// <summary>
    /// Gets what is tested.
    /// </summary>
    private PlatformRestoreCompletion Completion => Services.GetRequiredService<PlatformRestoreCompletion>();

    /// <summary>
    /// Gets the record of the erased accounts.
    /// </summary>
    private ErasureLedger Ledger => Services.GetRequiredService<ErasureLedger>();

    /// <inheritdoc />
    public void Dispose()
    {
        _services?.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_restore_cut_off_after_its_dump_is_finished_by_the_next_start()
    {
        var person = await AddPersonAsync("erased@odc.test");
        await AddPersonAsync("stays@odc.test");
        var organization = await AddDeletingOrganizationAsync();
        await Ledger.RecordAsync([person], Token);
        var marker = NewMarker();
        await Completion.WriteAsync(marker, Token);
        await using var start = await HoldStartAsync();

        var outcome = await Completion.SettleAsync(start, Token);

        Assert.NotNull(outcome);
        Assert.Equal(["GOING"], outcome.DeletionsCancelled);
        Assert.Equal((1, true, 0), (outcome.ErasedAgain, outcome.ErasuresKnown, outcome.ErasuresRefused));
        Assert.False(Completion.IsPending());
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.False(await master.RefreshTokenFamilies.AnyAsync(Token));
        var suspended = await master.Organizations.SingleAsync(o => o.Id == organization, Token);
        Assert.Equal((OrganizationState.Suspended, (string?)null, (DateTimeOffset?)null), (suspended.State, suspended.DeletionTicket, suspended.DeleteAfter));
        var erased = await master.Users.SingleAsync(u => u.Id == person, Token);
        Assert.True(erased.IsAnonymized);
        Assert.False(erased.IsActive);
        Assert.True(await master.Users.AnyAsync(static u => u.Email == "stays@odc.test", Token));
        Assert.Equal(1, await master.AuditEntries.CountAsync(static e => e.Action == AuditActions.OrganizationDeletionCancelled, Token));
        var entry = await master.AuditEntries.SingleAsync(static e => e.Action == AuditActions.PlatformRestored, Token);
        Assert.Contains(marker.BackupId.ToString("N"), entry.Details, StringComparison.Ordinal);
        Assert.Contains("GOING", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_restore_cut_off_before_its_marker_went_is_not_recorded_twice()
    {
        await AddPersonAsync("stays@odc.test");
        var marker = NewMarker();
        await Completion.WriteAsync(marker, Token);
        await using var start = await HoldStartAsync();
        Assert.NotNull(await Completion.FinishAsync(marker, start, Token));

        // The marker is there again, and so is an organization whose deletion was decided after the restore.
        await Completion.WriteAsync(marker, Token);
        var organization = await AddDeletingOrganizationAsync();
        var again = await Completion.SettleAsync(start, Token);

        Assert.NotNull(again);
        Assert.Empty(again.DeletionsCancelled);
        Assert.False(Completion.IsPending());
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.Equal(1, await master.AuditEntries.CountAsync(static e => e.Action == AuditActions.PlatformRestored, Token));
        Assert.Equal(OrganizationState.Deleting, (await master.Organizations.SingleAsync(o => o.Id == organization, Token)).State);
    }

    [Fact]
    public async Task A_marker_beside_a_master_the_dump_never_reached_only_goes()
    {
        await Completion.WriteAsync(NewMarker(), Token);
        await using var start = await HoldStartAsync();

        Assert.Null(await Completion.SettleAsync(start, Token));

        Assert.False(Completion.IsPending());
        await using var master = new MasterDbContext(database.MasterOptions);
        Assert.False(await master.AuditEntries.AnyAsync(Token));
    }

    [Fact]
    public async Task The_record_keeps_every_erased_account_once_and_trusts_only_sealed_lines()
    {
        Assert.False((await Ledger.ReadAsync(Token)).Exists);
        var (first, forged) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        Assert.Equal(1, await Ledger.RecordAsync([first], Token));
        Assert.Equal(0, await Ledger.RecordAsync([first], Token));
        var line = Assert.Single(await File.ReadAllLinesAsync(Ledger.File, Token));

        // Somebody who may only write into the folder names another account; a crash cuts the next line short.
        await File.AppendAllTextAsync(Ledger.File, line.Replace(first.ToString(), forged.ToString(), StringComparison.Ordinal) + "\n" + line[..20], Token);
        var record = await Ledger.ReadAsync(Token);
        Assert.Equal([first], record.Accounts);
        Assert.Equal(1, record.Refused);

        // The next line does not join the one cut short.
        var second = Guid.CreateVersion7();
        Assert.Equal(1, await Ledger.RecordAsync([second], Token));
        record = await Ledger.ReadAsync(Token);
        Assert.True(record.Accounts.SetEquals([first, second]));
        Assert.Equal(1, record.Refused);
    }

    [Fact]
    public async Task The_record_is_completed_from_the_accounts_erased_before_it()
    {
        await AddPersonAsync("stays@odc.test");
        var erased = await AddPersonAsync("gone@odc.test", static u => u.Anonymize());

        Assert.Equal(1, await Ledger.CompleteAsync(Token));
        Assert.Equal(0, await Ledger.CompleteAsync(Token));

        Assert.Equal([erased], (await Ledger.ReadAsync(Token)).Accounts);
    }

    [Fact]
    public async Task A_restored_organization_loses_the_data_and_positions_of_whoever_is_erased_in_the_master()
    {
        _ = Services;
        var erased = await AddPersonAsync("gone@odc.test", static u => u.Anonymize());
        await using (var restored = new OrganizationDbContext(database.OrganizationOptions))
        {
            var member = new Member(new MemberProfile(erased, "gone@odc.test", "Тест", "Тест", null, "+380501112233", null, true, false, null));
            member.SetPermissionOverrides([Permissions.Administration.AllOrganizations], []);
            var unit = new OrganizationUnit("ROOT", "Корінь", Guid.NewGuid(), null);
            member.SetPositions([(unit.Id, Guid.NewGuid(), null, true)]);
            restored.OrganizationUnits.Add(unit);
            restored.Members.Add(member);
            restored.Members.Add(new Member(new MemberProfile(Guid.CreateVersion7(), "stays@odc.test", "Тест", "Тест", null, null, null, true, false, null)));
            await restored.SaveChangesAsync(Token);
        }

        var traces = new RecordingTraces();
        await using var master = new MasterDbContext(database.MasterOptions);
        var profiles = await ErasedAccounts.ReadAsync(master, Token);
        await using (var organization = new OrganizationDbContext(database.OrganizationOptions))
        {
            Assert.Equal(1, await ErasedAccounts.ApplyAsync(organization, profiles, [traces], Token));
        }

        Assert.Equal([erased], traces.Forgotten);

        await using var after = new OrganizationDbContext(database.OrganizationOptions);
        Assert.Equal(0, await ErasedAccounts.ApplyAsync(after, profiles, [], Token));
        var copy = await after.Members.SingleAsync(m => m.Id == erased, Token);
        Assert.Equal(($"{erased:N}{User.AnonymizedDomain}", (string?)null, false), (copy.Email, copy.PhoneNumber, copy.IsActive));
        Assert.False(await after.StaffPositions.AnyAsync(Token));
        Assert.False(await after.UserPermissionOverrides.AnyAsync(Token));
        Assert.True(await after.Members.AnyAsync(static m => m.Email == "stays@odc.test", Token));
    }

    /// <summary>
    /// A marker of a restore.
    /// </summary>
    /// <returns>The marker.</returns>
    private static PlatformRestoreMarker NewMarker() => new(Guid.CreateVersion7(), Guid.NewGuid(), Now.AddDays(-3), "00", null);

    /// <summary>
    /// Takes the start's lock.
    /// </summary>
    /// <returns>The lock.</returns>
    private async Task<MasterLock> HoldStartAsync()
        => (await MasterLocks.TakeAsync(Services.GetRequiredService<MasterDatabase>().OwnerConnectionString, MasterLocks.Start, wait: true, Token))!;

    /// <summary>
    /// Adds an account with a sign-in.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="change">Changes the account before it is saved.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> AddPersonAsync(string email, Action<User>? change = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var user = new User(email, "Тест", "Тест", null) { NormalizedEmail = email.ToUpperInvariant(), PasswordHash = "hash" };
        if (change is not null)
        {
            user.SetActive(false);
            change(user);
        }

        master.Users.Add(user);
        master.RefreshTokenFamilies.Add(new RefreshTokenFamily(user.Id, [1], "stamp", "mfa", isPersistent: false, Now, Now.AddHours(1), null, null));
        await master.SaveChangesAsync(Token);
        return user.Id;
    }

    /// <summary>
    /// Adds an organization whose deletion was decided.
    /// </summary>
    /// <returns>The organization.</returns>
    private async Task<Guid> AddDeletingOrganizationAsync()
    {
        var organization = new Organization(Guid.CreateVersion7(), "GOING", "Іде", "odc_org_going");
        organization.Suspend();
        organization.BeginDeletion("ticket", Now);
        await using var scope = Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.Organizations.Add(organization);
        await master.SaveChangesAsync(Token);
        return organization.Id;
    }

    /// <summary>
    /// Builds the services on the emptied databases.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Build()
    {
        database.Reset();
        string connection;
        using (var master = new MasterDbContext(database.MasterOptions))
        {
            connection = master.Database.GetConnectionString()!;
        }

        var services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<MasterDbContext>(options => database.UseMaster(options))
            .AddScoped<OrganizationContext>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IHostEnvironment>(_folder.Environment)
            .AddSingleton(Options.Create(new StorageOptions()))
            .AddSingleton(Options.Create(new OrganizationOptions { SeparateRoles = false }))
            .AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()))
            .AddSingleton(new MasterDatabase(connection, new DatabaseOptions { SeparateRole = false }))
            .AddSingleton(provider => new OrganizationDatabases(connection, provider.GetRequiredService<OrganizationSecrets>(), provider.GetRequiredService<IOptions<OrganizationOptions>>()))
            .AddSingleton<OrganizationDatabaseAdmin>()
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<OrganizationScopes>()
            .AddSingleton<AccessCache>()
            .AddSingleton<PlatformAdministrators>()
            .AddSingleton<FileKeys>()
            .AddSingleton<IMediaStorage, LocalMediaStorage>()
            .AddSingleton(new AuditAnchors(Path.Combine(_folder.Path, "chain")))
            .AddSingleton<AuditChainKeys>()
            .AddSingleton(provider => new ErasureLedger(
                Path.Combine(_folder.Path, "audit", ErasureLedger.FileName),
                provider.GetRequiredService<AuditChainKeys>(),
                provider.GetRequiredService<IServiceScopeFactory>(),
                TimeProvider.System))
            .AddSingleton<AccountAnonymization>()
            .AddSingleton<PlatformRestoreCompletion>()
            .BuildServiceProvider();
        services.GetRequiredService<AuditChainKeys>().Use(new AuditChainKey(RandomNumberGenerator.GetBytes(32)));
        return services;
    }
}
