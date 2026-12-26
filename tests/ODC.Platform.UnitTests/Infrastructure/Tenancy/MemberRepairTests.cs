using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The queue of the member copies (<see cref="MemberRepairs"/>) on the real master database: a change of an account leaves
/// its row in the very transaction of the change, so nothing between the two databases loses a copy — a process that died,
/// a request cut off, an organization that is down; repeated requests are one row; two processes never take the same row;
/// and a copy written late never stands over a newer one.
/// </summary>
/// <param name="database">The test databases of the class (the organizations' stay in memory, one per organization).</param>
public sealed class MemberRepairTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The clock of the queue.
    /// </summary>
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The organization that always works.
    /// </summary>
    private readonly Organization _good = Ready("GOOD");

    /// <summary>
    /// The organization that is down while <see cref="_down"/> says so.
    /// </summary>
    private readonly Organization _shaky = Ready("SHAKY");

    /// <summary>
    /// A part of the names of the databases in memory, this test's own.
    /// </summary>
    private readonly string _names = Guid.NewGuid().ToString("N");

    /// <summary>
    /// The services (built on first use, after the database was emptied).
    /// </summary>
    private ServiceProvider? _services;

    /// <summary>
    /// Whether the database of <see cref="_shaky"/> is down.
    /// </summary>
    private bool _down;

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the services: the master with the interceptors that keep the copies, and the organizations.
    /// </summary>
    private ServiceProvider Services => _services ??= new ServiceCollection()
        .AddLogging()
        .AddSingleton<TimeProvider>(_time)
        .AddSingleton<OrganizationSchema>()
        .AddSingleton<OrganizationRegistry>()
        .AddSingleton<OrganizationScopes>()
        .AddSingleton<MemberRepairs>()
        .AddSingleton<MemberCopies>()
        .AddScoped<OrganizationContext>()
        .AddScoped(static provider => new MemberSync(provider.GetRequiredService<MemberCopies>().CopyAsync, provider.GetRequiredService<MemberRepairs>()))
        .AddScoped<MemberQueueInterceptor>()
        .AddDbContext<MasterDbContext>((provider, options) => database.UseMaster(options)
            .AddInterceptors(provider.GetRequiredService<MemberQueueInterceptor>(), provider.GetRequiredService<MemberSync>()))
        .AddScoped(provider => OpenOrganization(provider.GetRequiredService<OrganizationContext>().Require()))
        .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

    /// <summary>
    /// Gets the queue.
    /// </summary>
    private MemberRepairs Queue => Services.GetRequiredService<MemberRepairs>();

    /// <summary>
    /// Gets what writes the copies.
    /// </summary>
    private MemberCopies Copies => Services.GetRequiredService<MemberCopies>();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services?.DisposeAsync() ?? ValueTask.CompletedTask;

    [Fact]
    public async Task A_changed_profile_is_copied_at_once_and_leaves_nothing_in_the_queue()
    {
        var user = await PersonAsync(_good, _shaky);

        await ChangeAsync(user, static u => u.UpdatePersonalData("Коваль", "Іван", null, null));

        Assert.Empty(await RowsAsync());
        Assert.Equal("Коваль", (await CopyOfAsync(_good, user))!.LastName);
        Assert.Equal("Коваль", (await CopyOfAsync(_shaky, user))!.LastName);
    }

    [Fact]
    public async Task A_sign_in_waits_for_no_organization_and_the_round_writes_it()
    {
        var user = await PersonAsync(_good, _shaky);
        _down = true;

        await ChangeAsync(user, u => u.RecordSignIn(_time.GetUtcNow()));

        // The row stands with the change itself, due at once; no organization was touched.
        var row = Assert.Single(await RowsAsync());
        Assert.Equal((user, (Guid?)null, 1L, _time.GetUtcNow()), (row.UserId, row.OrganizationId, row.Revision, row.NextAttemptAt));
        Assert.Null((await CopyOfAsync(_good, user))?.LastSignInAt);

        // Another sign-in before the round is the same row.
        _time.Advance(TimeSpan.FromSeconds(10));
        await ChangeAsync(user, u => u.RecordSignIn(_time.GetUtcNow()));
        Assert.Equal(2, Assert.Single(await RowsAsync()).Revision);

        _down = false;
        Assert.Equal(1, await Copies.RepairAsync(Token));
        Assert.Empty(await RowsAsync());
        Assert.Equal(_time.GetUtcNow(), (await CopyOfAsync(_good, user))!.LastSignInAt);
        Assert.Equal(_time.GetUtcNow(), (await CopyOfAsync(_shaky, user))!.LastSignInAt);
    }

    [Fact]
    public async Task A_change_rolled_back_asks_for_nothing_and_one_committed_in_a_transaction_does()
    {
        var user = await PersonAsync(_good);

        await using (var scope = Services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            await using var transaction = await master.Database.BeginTransactionAsync(Token);
            (await master.Users.SingleAsync(u => u.Id == user, Token)).RecordSignIn(_time.GetUtcNow());
            await master.SaveChangesAsync(Token);
            await transaction.RollbackAsync(Token);
        }

        Assert.Empty(await RowsAsync());

        // A profile and a sign-in in one transaction: the copy holds both, and nothing waits.
        await using (var scope = Services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            await using var transaction = await master.Database.BeginTransactionAsync(Token);
            var account = await master.Users.SingleAsync(u => u.Id == user, Token);
            account.UpdatePersonalData("Коваль", "Іван", null, null);
            await master.SaveChangesAsync(Token);
            account.RecordSignIn(_time.GetUtcNow());
            await master.SaveChangesAsync(Token);
            Assert.Null(await CopyOfAsync(_good, user));
            await transaction.CommitAsync(Token);
        }

        Assert.Empty(await RowsAsync());
        var copy = await CopyOfAsync(_good, user);
        Assert.Equal(("Коваль", (DateTimeOffset?)_time.GetUtcNow()), (copy!.LastName, copy.LastSignInAt));
    }

    [Fact]
    public async Task What_a_dead_process_left_is_written_by_another_one_after_the_grace()
    {
        var user = await PersonAsync(_good);

        // The process died between the commit and the copy: only the row of the transaction is left.
        await using (var master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(Dying()).Options))
        {
            (await master.Users.SingleAsync(u => u.Id == user, Token)).UpdatePersonalData("Коваль", "Іван", null, null);
            await master.SaveChangesAsync(Token);
        }

        Assert.Equal(_time.GetUtcNow() + MemberRepairs.Grace, Assert.Single(await RowsAsync()).NextAttemptAt);
        Assert.Equal(0, await Copies.RepairAsync(Token));

        _time.Advance(MemberRepairs.Grace);
        Assert.Equal(1, await Copies.RepairAsync(Token));
        Assert.Equal("Коваль", (await CopyOfAsync(_good, user))!.LastName);
        Assert.Empty(await RowsAsync());

        IInterceptor[] Dying()
        {
            var sync = new MemberSync(static (_, _, _) => Task.CompletedTask, Queue);
            return [new MemberQueueInterceptor(sync), sync];
        }
    }

    [Fact]
    public async Task An_organization_that_is_down_keeps_a_row_of_its_own_tried_again_after_growing_pauses()
    {
        var user = await PersonAsync(_good, _shaky);
        _down = true;

        await ChangeAsync(user, static u => u.UpdatePersonalData("Коваль", "Іван", null, null));

        // The other organization has its copy; the failed one alone waits.
        Assert.Equal("Коваль", (await CopyOfAsync(_good, user))!.LastName);
        var row = Assert.Single(await RowsAsync());
        Assert.Equal(((Guid?)_shaky.Id, 0), (row.OrganizationId, row.Attempts));

        var pauses = new List<TimeSpan>();
        for (var attempt = 0; attempt < 6; attempt++)
        {
            _time.SetUtcNow(row.NextAttemptAt);
            Assert.Equal(1, await Copies.RepairAsync(Token));
            row = Assert.Single(await RowsAsync());
            Assert.Equal((attempt + 1, (DateTimeOffset?)null), (row.Attempts, row.LeasedUntil));
            pauses.Add(row.NextAttemptAt - _time.GetUtcNow());
        }

        Assert.Equal([1d, 2d, 4d, 8d, 15d, 15d], pauses.Select(static p => p.TotalMinutes));

        _down = false;
        _time.SetUtcNow(row.NextAttemptAt);
        await Copies.RepairAsync(Token);
        Assert.Equal("Коваль", (await CopyOfAsync(_shaky, user))!.LastName);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task An_organization_marked_as_failed_in_this_process_keeps_its_copies_waiting()
    {
        var user = await PersonAsync(_shaky);
        var schema = Services.GetRequiredService<OrganizationSchema>();
        schema.Failed(_shaky.Id);

        await ChangeAsync(user, static u => u.UpdatePersonalData("Коваль", "Іван", null, null));
        var row = Assert.Single(await RowsAsync());
        Assert.Equal(_shaky.Id, row.OrganizationId);

        schema.Prepared(_shaky.Id);
        _time.SetUtcNow(row.NextAttemptAt);
        await Copies.RepairAsync(Token);
        Assert.Equal("Коваль", (await CopyOfAsync(_shaky, user))!.LastName);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task Two_processes_never_claim_the_same_row_and_a_crash_gives_it_back_after_the_lease()
    {
        var user = await PersonAsync(_good);
        await ChangeAsync(user, u => u.RecordSignIn(_time.GetUtcNow()));

        var claims = await Task.WhenAll(Queue.ClaimAsync(Token), Queue.ClaimAsync(Token));
        Assert.Single(claims.SelectMany(static c => c));
        Assert.Empty(await Queue.ClaimAsync(Token));

        _time.Advance(MemberRepairs.Lease);
        var again = Assert.Single(await Queue.ClaimAsync(Token));

        // Given back untried, it is due again at once and no attempt was counted.
        await Queue.ReleaseAsync([again], Token);
        Assert.Equal((0, (DateTimeOffset?)null), (Assert.Single(await RowsAsync()).Attempts, Assert.Single(await RowsAsync()).LeasedUntil));
        Assert.Single(await Queue.ClaimAsync(Token));
    }

    [Fact]
    public async Task A_change_made_while_its_copies_are_written_is_not_lost()
    {
        var user = await PersonAsync(_good);
        await ChangeAsync(user, u => u.RecordSignIn(_time.GetUtcNow()));
        var claimed = Assert.Single(await Queue.ClaimAsync(Token));

        // The person signed in again after the profile was read.
        await ChangeAsync(user, u => u.RecordSignIn(_time.GetUtcNow() + TimeSpan.FromSeconds(1)));
        await Queue.CompleteAsync([claimed], Token);

        var row = Assert.Single(await RowsAsync());
        Assert.Null(row.LeasedUntil);
        Assert.True(row.Revision > claimed.Revision);

        // Whoever writes a copy whose row is gone — a newer copy may stand there by now — asks once more.
        await Queue.CompleteAsync([.. await Queue.ClaimAsync(Token)], Token);
        Assert.Empty(await RowsAsync());
        await Queue.CompleteAsync([claimed], Token);
        Assert.Single(await RowsAsync());
    }

    [Fact]
    public async Task A_suspended_or_deleted_organization_and_a_deleted_account_leave_nothing_waiting()
    {
        var user = await PersonAsync(_good);
        var other = await PersonAsync(_good);
        await Queue.AddAsync(_good.Id, [user, other, user], Token);
        await Queue.AddAsync(Guid.NewGuid(), [user], Token);
        Assert.Equal(2, (await RowsAsync()).Count);

        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            await master.Users.Where(u => u.Id == other).ExecuteDeleteAsync(Token);
            (await master.Organizations.SingleAsync(o => o.Id == _good.Id, Token)).Suspend();
            await master.SaveChangesAsync(Token);
        }

        Assert.Equal(user, Assert.Single(await RowsAsync()).UserId);
        _time.Advance(MemberRepairs.FirstPause);
        Assert.Equal(1, await Copies.RepairAsync(Token));
        Assert.Empty(await RowsAsync());
        Assert.Null(await CopyOfAsync(_good, user));
    }

    /// <summary>
    /// An active organization with the latest schema.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The organization.</returns>
    private static Organization Ready(string code)
    {
        var organization = new Organization(Guid.NewGuid(), code, code, "odc_tests_" + code.ToLowerInvariant());
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), DateTimeOffset.UnixEpoch);
        return organization;
    }

    /// <summary>
    /// Opens the database of an organization, in memory.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The context.</returns>
    private OrganizationDbContext OpenOrganization(Organization organization)
        => _down && organization.Id == _shaky.Id
            ? throw new InvalidOperationException("The database of the organization is down.")
            : new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
                .UseInMemoryDatabase(_names + organization.Code)
                .ReplaceService<IModelCustomizer, InMemoryModel>()
                .Options);

    /// <summary>
    /// Adds an account that works in organizations, with no copy yet and nothing in the queue.
    /// </summary>
    /// <param name="organizations">The organizations.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> PersonAsync(params Organization[] organizations)
    {
        if (_services is null)
        {
            database.Reset();
        }

        await using var master = new MasterDbContext(database.MasterOptions);
        foreach (var organization in organizations)
        {
            if (!await master.Organizations.AnyAsync(o => o.Id == organization.Id, Token))
            {
                master.Organizations.Add(organization);
            }
        }

        var user = new User($"{Guid.NewGuid():N}@odc.test", "Петренко", "Іван", null);
        master.Users.Add(user);
        master.Memberships.AddRange(organizations.Select(o => new Membership(user.Id, o.Id, _time.GetUtcNow())));
        await master.SaveChangesAsync(Token);
        _ = Services;
        return user.Id;
    }

    /// <summary>
    /// Changes an account in a request of its own.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeAsync(Guid userId, Action<User> change)
    {
        await using var scope = Services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        change(await master.Users.SingleAsync(u => u.Id == userId, Token));
        await master.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Reads the queue.
    /// </summary>
    /// <returns>The rows.</returns>
    private async Task<List<MemberRepair>> RowsAsync()
    {
        await using var master = new MasterDbContext(database.MasterOptions);
        return await master.MemberRepairs.AsNoTracking().ToListAsync(Token);
    }

    /// <summary>
    /// Reads an organization's copy of an account.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="userId">The account.</param>
    /// <returns>The copy, if there is one.</returns>
    private async Task<Member?> CopyOfAsync(Organization organization, Guid userId)
    {
        var down = _down;
        _down = false;
        try
        {
            await using var db = OpenOrganization(organization);
            return await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == userId, Token);
        }
        finally
        {
            _down = down;
        }
    }
}
