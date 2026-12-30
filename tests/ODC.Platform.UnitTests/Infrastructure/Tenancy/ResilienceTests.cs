using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// What keeps working when a part does not: e-mails tried again with growing pauses, only real profile changes copied at
/// once (a sign-in waits in the queue: <see cref="MemberRepairTests"/>), a registry read that raced a change done again,
/// and work across organizations that leaves out an organization which is behind or fails, except for decisions that
/// need every organization.
/// </summary>
/// <param name="database">The test databases of the class: the master database of the tests that use one (the
/// organizations' databases of the work across organizations stay in memory, one per organization: only that work runs
/// there).</param>
public sealed class ResilienceTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A fixed moment.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_failed_e_mail_is_tried_again_later_and_given_up_after_its_attempts()
    {
        var email = new OutboxEmail([1, 2, 3], Now);
        Assert.Equal(Now, email.NextAttemptAt);

        email.Failed(Now, "SocketException");
        Assert.Equal(Now.AddMinutes(1), email.NextAttemptAt);
        email.Failed(Now, "SocketException");
        Assert.Equal(Now.AddMinutes(2), email.NextAttemptAt);
        Assert.Null(email.FailedAt);

        for (var attempt = 3; attempt < OutboxEmail.MaxAttempts; attempt++)
        {
            email.Failed(Now, "SmtpCommandException 451");
            Assert.True(email.NextAttemptAt > Now);
        }

        email.Failed(Now, "SmtpCommandException 451");
        Assert.Equal(Now, email.FailedAt);
        Assert.Equal(OutboxEmail.MaxAttempts, email.Attempts);
        Assert.Equal("SmtpCommandException 451", email.LastError);
    }

    [Fact]
    public void A_refused_e_mail_is_dead_at_once_and_comes_back_only_by_the_operator_and_an_untried_one_waits_without_an_attempt()
    {
        // Review R4-W01: an untried message put off with the one that met a failure of the session counts no attempt.
        var untried = new OutboxEmail([1, 2, 3], Now);
        untried.Postpone(Now.AddMinutes(5), "SocketException");
        Assert.Equal((0, Now.AddMinutes(5), (DateTimeOffset?)null, "SocketException"), (untried.Attempts, untried.NextAttemptAt, untried.FailedAt, untried.LastError));
        Assert.False(untried.Revive());

        // Review R4-W02: a refusal for good keeps the message dead for the operator, who brings it back with its
        // attempts forgotten and its last error kept until it is sent or fails again.
        var refused = new OutboxEmail([1, 2, 3], Now);
        refused.Refused(Now, "SmtpCommandException 550 5.1.1");
        Assert.Equal((1, (DateTimeOffset?)Now, "SmtpCommandException 550 5.1.1"), (refused.Attempts, refused.FailedAt, refused.LastError));

        // Review R4-A02: due at a moment past on every server's clock.
        Assert.True(refused.Revive());
        Assert.Equal((0, (DateTimeOffset?)null, OutboxEmail.DueAtOnce, "SmtpCommandException 550 5.1.1"), (refused.Attempts, refused.FailedAt, refused.NextAttemptAt, refused.LastError));
        Assert.False(refused.Revive());
    }

    [Fact]
    public async Task Only_real_profile_changes_are_copied_at_once_and_a_sign_in_waits_in_the_queue()
    {
        database.Reset();
        var copied = new List<MemberProfile>();
        var sync = new MemberSync(
            (profiles, _, _) =>
            {
                copied.AddRange(profiles);
                return Task.CompletedTask;
            },
            new MemberRepairs(null!, TimeProvider.System));

        // The rows of the queue are written as the transaction commits, by the interceptor that stands before the copies.
        await using var master = new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions)
            .AddInterceptors(new MemberQueueInterceptor(sync), sync)
            .Options);
        var user = new User("petrenko@odc.test", "Петренко", "Іван", null);
        master.Users.Add(user);
        await master.SaveChangesAsync(Token);
        Assert.Single(copied);

        // A failed sign-in or a new security stamp is not the profile.
        user.AccessFailedCount = 3;
        user.SecurityStamp = Guid.NewGuid().ToString();
        await master.SaveChangesAsync(Token);
        Assert.Single(copied);
        Assert.Equal(1, await RevisionAsync());

        // Signing in never waits for the organizations' databases.
        user.RecordSignIn(Now);
        await master.SaveChangesAsync(Token);
        Assert.Single(copied);
        Assert.Equal(2, await RevisionAsync());

        user.UpdatePersonalData("Петренко-Коваль", "Іван", null, null);
        await master.SaveChangesAsync(Token);
        Assert.Equal(2, copied.Count);
        Assert.Equal("Петренко-Коваль", copied[^1].LastName);

        // A blocked account, saved the way the identity store does it: attached again (which accepts the pending
        // changes) and updated (which marks every property).
        user.SetActive(false);
        MemberSync.RememberBefore(master, user);
        master.Attach(user);
        master.Update(user);
        await master.SaveChangesAsync(Token);
        Assert.Equal(3, copied.Count);
        Assert.False(copied[^1].IsActive);

        // A failed attempt saved the same way is still not the profile.
        user.AccessFailedCount = 4;
        MemberSync.RememberBefore(master, user);
        master.Attach(user);
        master.Update(user);
        await master.SaveChangesAsync(Token);
        Assert.Equal(3, copied.Count);
        Assert.Equal(4, await RevisionAsync());

        // How many of the changes asked for the copies.
        async Task<long> RevisionAsync()
        {
            await using var check = new MasterDbContext(database.MasterOptions);
            return (await check.MemberRepairs.AsNoTracking().SingleAsync(Token)).Revision;
        }
    }

    [Fact]
    public async Task A_copy_another_request_wrote_first_is_written_over_instead_of_failing()
    {
        // The parallel requests of a page a platform administrator opens in an organization for the first time all copy
        // the profile; every one but the first met the primary key and answered 409 `duplicate`.
        database.Reset();
        var profile = MemberProfile.Of(new User("kovalenko@odc.test", "Коваленко", "Олена", null));
        var saves = 0;
        var racing = new BeforeSaving(async () =>
        {
            if (Interlocked.Increment(ref saves) == 1)
            {
                await using var other = new OrganizationDbContext(database.OrganizationOptions);
                await MemberSync.CopyAsync(other, [profile], Token);
            }
        });
        await using (var organization = new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>(database.OrganizationOptions)
            .AddInterceptors(racing)
            .Options))
        {
            await MemberSync.CopyAsync(organization, [profile with { FirstName = "Ольга" }], Token);
        }

        Assert.Equal(2, saves);
        await using var check = new OrganizationDbContext(database.OrganizationOptions);
        var member = await check.Members.AsNoTracking().SingleAsync(Token);
        Assert.Equal((profile.Id, "Ольга"), (member.Id, member.FirstName));
    }

    [Fact]
    public async Task A_registry_read_that_raced_a_change_is_not_kept()
    {
        database.Reset();
        OrganizationRegistry? registry = null;
        var raced = false;
        var interceptor = new OnMaterialized(() =>
        {
            // A change saved and announced while the first read is still under way.
            if (!raced)
            {
                raced = true;
                using var other = new MasterDbContext(database.MasterOptions);
                other.Organizations.Add(Ready("LATE"));
                other.SaveChanges();
                registry!.Invalidate();
            }
        });
        await using var services = new ServiceCollection()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o).AddInterceptors(interceptor))
            .BuildServiceProvider();
        await using (var scope = services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            master.Organizations.Add(Ready("FIRST"));
            await master.SaveChangesAsync(Token);
        }

        using (registry = new OrganizationRegistry(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System))
        {
            var all = await registry.GetAllAsync(Token);

            Assert.True(raced);
            Assert.Equal("FIRST,LATE", string.Join(",", all.Select(static o => o.Code).Order()));
            Assert.Same(all, await registry.GetAllAsync(Token));
        }
    }

    [Fact]
    public async Task Work_across_organizations_leaves_out_one_that_is_behind_or_fails_but_a_decision_needs_every_one()
    {
        var behind = Ready("BEHIND");
        behind.Migrated("20200101000000_Old", Now);
        await using var world = await WorldAsync(Ready("GOOD"), Ready("FAILS"), behind);
        await using var scope = world.CreateAsyncScope();
        var across = scope.ServiceProvider.GetRequiredService<IAcrossOrganizations>();

        var gathered = await across.ReadEveryAsync(static db => db.Members.CountAsync(Token), Token);

        Assert.Equal("GOOD", Assert.Single(gathered).Organization.Code);
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => across.ReadEveryCompleteAsync(static db => db.Members.CountAsync(Token), Token));
    }

    [Fact]
    public async Task The_permissions_of_an_account_leave_out_a_failing_organization_but_a_decision_on_the_account_fails()
    {
        var (fails, suspended) = (Ready("FAILS"), Ready("SUSPENDED"));
        suspended.Suspend();
        await using var world = await WorldAsync(fails, suspended);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var account = new User("member@odc.test", "Учасник", "У", null);
        master.Users.Add(account);
        master.Memberships.AddRange(new Membership(account.Id, fails.Id, Now), new Membership(account.Id, suspended.Id, Now));
        await master.SaveChangesAsync(Token);
        var permissions = new AccountPermissions(world.GetRequiredService<IServiceScopeFactory>(), world.GetRequiredService<OrganizationRegistry>(), world.GetRequiredService<OrganizationScopes>());

        Assert.Empty(await permissions.GetUnionAsync(account.Id, Token));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => permissions.GetCompleteUnionAsync(account.Id, Token));

        // A suspended organization's permissions count nowhere: it is no reason to refuse.
        master.Memberships.Remove(await master.Memberships.SingleAsync(m => m.OrganizationId == fails.Id, Token));
        await master.SaveChangesAsync(Token);
        world.GetRequiredService<AccessCache>().Changed();
        Assert.Empty(await permissions.GetCompleteUnionAsync(account.Id, Token));
    }

    [Fact]
    public async Task A_token_waits_for_no_organization_that_hangs()
    {
        // Review R1-E03: the renewal lasted as long as the read of one frozen database, longer than a web process waits.
        var (hangs, good) = (Ready("HANGS"), Ready("GOOD"));
        await using var world = await WorldAsync(hangs, good);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var account = new User("member@odc.test", "Учасник", "У", null);
        master.Users.Add(account);
        master.Memberships.AddRange(new Membership(account.Id, hangs.Id, Now), new Membership(account.Id, good.Id, Now));
        await master.SaveChangesAsync(Token);
        IAccountPermissions permissions = new AccountPermissions(world.GetRequiredService<IServiceScopeFactory>(), world.GetRequiredService<OrganizationRegistry>(), world.GetRequiredService<OrganizationScopes>());

        var held = await permissions.GetPromptUnionAsync(account.Id, Token).WaitAsync(TimeSpan.FromSeconds(20), Token);

        Assert.Equal(["documents.view"], held);
    }

    [Fact]
    public async Task Memberships_follow_the_positions_of_the_organization_at_start()
    {
        var organization = Ready("ORG");
        await using var world = await WorldAsync(organization);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var (stays, gone, missing) = (new User("stays@odc.test", "А", "А", null), new User("gone@odc.test", "Б", "Б", null), new User("missing@odc.test", "В", "В", null));
        master.Users.AddRange(stays, gone, missing);
        master.Memberships.AddRange(new Membership(stays.Id, organization.Id, Now), new Membership(gone.Id, organization.Id, Now));
        await master.SaveChangesAsync(Token);
        var memberships = scope.ServiceProvider.GetRequiredService<Memberships>();

        // The departure is announced while the membership still stands (review R5-T03).
        var announced = new List<Guid>();
        var (added, left) = await memberships.ReconcileAsync(
            organization.Id,
            [stays.Id, missing.Id],
            async leaving =>
            {
                Assert.True(await master.Memberships.AsNoTracking().AnyAsync(m => m.UserId == gone.Id && m.OrganizationId == organization.Id, Token));
                announced.AddRange(leaving);
                return leaving;
            },
            Token);

        Assert.Equal(1, added);
        Assert.Equal([gone.Id], left);
        Assert.Equal([gone.Id], announced);
        Assert.Equal(
            new[] { stays.Id, missing.Id }.Order(),
            (await master.Memberships.AsNoTracking().Where(m => m.OrganizationId == organization.Id).Select(static m => m.UserId).ToListAsync(Token)).Order());
        var again = await memberships.ReconcileAsync(organization.Id, [stays.Id, missing.Id], Everyone, Token);
        Assert.Equal((0, 0), (again.Added, again.Left.Count));
    }

    [Fact]
    public async Task A_departure_that_could_not_be_announced_leaves_the_membership_for_the_next_start()
    {
        var organization = Ready("ORG");
        await using var world = await WorldAsync(organization);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var (gone, back) = (new User("gone@odc.test", "Б", "Б", null), new User("back@odc.test", "В", "В", null));
        master.Users.AddRange(gone, back);
        master.Memberships.AddRange(new Membership(gone.Id, organization.Id, Now), new Membership(back.Id, organization.Id, Now));
        await master.SaveChangesAsync(Token);
        var memberships = scope.ServiceProvider.GetRequiredService<Memberships>();

        // The organization's database refused the announcement: nothing ended, so nothing is lost.
        await Assert.ThrowsAsync<InvalidOperationException>(() => memberships.ReconcileAsync(organization.Id, [], static _ => throw new InvalidOperationException("down"), Token));
        Assert.Equal(2, await master.Memberships.CountAsync(m => m.OrganizationId == organization.Id, Token));

        // A person given a position back meanwhile is not announced, and keeps the membership.
        var (_, left) = await memberships.ReconcileAsync(organization.Id, [], leaving => Task.FromResult<IReadOnlyCollection<Guid>>([.. leaving.Where(id => id == gone.Id)]), Token);
        Assert.Equal([gone.Id], left);
        Assert.Equal([back.Id], await master.Memberships.Where(m => m.OrganizationId == organization.Id).Select(static m => m.UserId).ToListAsync(Token));
    }

    [Fact]
    public async Task Leaving_an_organization_takes_away_the_admission_it_granted()
    {
        var organization = Ready("ORG");
        await using var world = await WorldAsync(organization);
        await using var scope = world.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var hired = new User("hired@odc.test", "Г", "Г", null);
        master.Users.Add(hired);

        // A guest signer first, then hired: the admission of the guest's time must not outlive the job (review R2-T01).
        master.Participations.Add(new Participation(hired.Id, organization.Id, Now, admitted: true));
        master.Memberships.Add(new Membership(hired.Id, organization.Id, Now));
        await master.SaveChangesAsync(Token);
        var memberships = scope.ServiceProvider.GetRequiredService<Memberships>();

        Assert.Equal([hired.Id], await memberships.SyncAsync(organization.Id, [(hired.Id, false)], Token));

        Assert.Empty(await memberships.GetAdmissionsAsync(hired.Id, Token));
        Assert.False((await master.Participations.AsNoTracking().SingleAsync(p => p.UserId == hired.Id, Token)).Admitted);
    }

    [Fact]
    public async Task A_participation_is_recorded_once()
    {
        var organization = Ready("ORG");
        await using var world = await WorldAsync(organization);
        await using var scope = world.CreateAsyncScope();
        var memberships = scope.ServiceProvider.GetRequiredService<Memberships>();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var account = new User("guest@odc.test", "Гість", "Г", null);
        master.Users.Add(account);
        await master.SaveChangesAsync(Token);
        var guest = account.Id;

        await memberships.ParticipateAsync(organization.Id, [guest, guest], admitted: true, Token);
        await memberships.ParticipateAsync(organization.Id, [guest], admitted: true, Token);

        Assert.Equal([organization.Id], await memberships.GetParticipationsAsync(guest, Token));
    }

    [Fact]
    public async Task Participations_nothing_is_left_of_go_and_admissions_without_grounds_are_taken_away()
    {
        var organization = Ready("ORG");
        await using var world = await WorldAsync(organization);
        await using var scope = world.CreateAsyncScope();
        var memberships = scope.ServiceProvider.GetRequiredService<Memberships>();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var signer = new User("signer@odc.test", "Підписант", "П", null);
        var reader = new User("reader@odc.test", "Читач", "Ч", null);
        var gone = new User("gone@odc.test", "Колишній", "К", null);
        var back = new User("back@odc.test", "Повернений", "П", null);
        master.Users.AddRange(signer, reader, gone, back);
        await master.SaveChangesAsync(Token);
        await memberships.ParticipateAsync(organization.Id, [signer.Id, reader.Id, gone.Id, back.Id], admitted: true, Token);

        // The person brought back is let in again while the start settles the participations (another server).
        var calls = 0;
        Task<IReadOnlyDictionary<Guid, bool>> EvidenceAsync(IReadOnlyCollection<Guid> people)
        {
            calls++;
            var found = new Dictionary<Guid, bool> { [signer.Id] = true, [reader.Id] = false };
            if (calls > 1)
            {
                found[back.Id] = true;
            }

            return Task.FromResult<IReadOnlyDictionary<Guid, bool>>(found.Where(e => people.Contains(e.Key)).ToDictionary());
        }

        Assert.Equal((2, 1), await memberships.SettleParticipationsAsync(organization.Id, EvidenceAsync, Token));

        var left = await master.Participations.AsNoTracking().Where(p => p.OrganizationId == organization.Id).ToDictionaryAsync(static p => p.UserId, static p => p.Admitted, Token);
        Assert.Equal(new Dictionary<Guid, bool> { [signer.Id] = true, [reader.Id] = false, [back.Id] = true }.OrderBy(static e => e.Key), left.OrderBy(static e => e.Key));
        Assert.Empty(await memberships.GetParticipationsAsync(gone.Id, Token));
        Assert.Empty(await memberships.GetAdmissionsAsync(reader.Id, Token));
        Assert.Equal((0, 0), await memberships.SettleParticipationsAsync(organization.Id, EvidenceAsync, Token));
    }

    [Fact]
    public async Task Work_in_an_organization_that_is_not_ready_does_not_run()
    {
        var suspended = Ready("SUSPENDED");
        suspended.Suspend();
        await using var world = await WorldAsync(suspended);
        var scopes = world.GetRequiredService<OrganizationScopes>();
        var ran = false;

        var (done, _) = await scopes.TryRunAsync(
            suspended,
            _ =>
            {
                ran = true;
                return Task.FromResult(0);
            },
            Token);

        Assert.False(done);
        Assert.False(ran);
    }

    /// <summary>
    /// Announces every departure it is given (the organization's database took them all).
    /// </summary>
    /// <param name="leaving">The people leaving.</param>
    /// <returns>All of them.</returns>
    private static Task<IReadOnlyCollection<Guid>> Everyone(IReadOnlyCollection<Guid> leaving) => Task.FromResult(leaving);

    /// <summary>
    /// An active organization with the latest schema.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The organization.</returns>
    private static Organization Ready(string code)
    {
        var organization = new Organization(Guid.NewGuid(), code, code, "odc_tests_" + code.ToLowerInvariant());
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), Now);
        return organization;
    }

    /// <summary>
    /// The services of work across organizations with the given registry: the master on PostgreSQL (emptied first), the
    /// organizations' databases in memory (one per organization; "FAILS" is down, "HANGS" answers no question about
    /// permissions).
    /// </summary>
    /// <param name="organizations">The registry.</param>
    /// <returns>The services.</returns>
    private async Task<ServiceProvider> WorldAsync(params Organization[] organizations)
    {
        database.Reset();
        var services = new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .AddScoped(static provider => provider.GetRequiredService<OrganizationContext>().Require().Code == "FAILS"
                ? throw new InvalidOperationException("The database of the organization is down.")
                : new OrganizationDbContext(new DbContextOptionsBuilder<OrganizationDbContext>()
                    .UseInMemoryDatabase(provider.GetRequiredService<OrganizationContext>().Require().Code)
                    .ReplaceService<IModelCustomizer, InMemoryModel>()
                    .Options))
            .AddScoped<OrganizationContext>()
            .AddScoped<IPermissionResolver, Resolver>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<OrganizationScopes>()
            .AddSingleton<AccessCache>()
            .AddScoped<Memberships>()
            .AddScoped<Workplaces>()
            .AddSingleton(new OrganizationSecrets(new EphemeralDataProtectionProvider()))
            .AddSingleton(static provider => new OrganizationDatabases(
                "Host=organizations.invalid;Database=odc;Username=odc;Password=none",
                provider.GetRequiredService<OrganizationSecrets>(),
                Options.Create(new OrganizationOptions())))
            .AddSingleton<OrganizationDatabaseAdmin>()
            .AddScoped<IAcrossOrganizations, AcrossOrganizations>()
            .BuildServiceProvider();
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            db.Organizations.AddRange(organizations);
            await db.SaveChangesAsync(Token);
        }

        return services;
    }

    /// <summary>
    /// Everybody's permissions in an organization, by its code: "FAILS" is down and "HANGS" never answers, whatever is
    /// cancelled.
    /// </summary>
    /// <param name="organization">The organization.</param>
    private sealed class Resolver(OrganizationContext organization) : IPermissionResolver
    {
        /// <inheritdoc />
        public async Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken)
        {
            var code = organization.Require().Code;
            if (code == "FAILS")
            {
                throw new InvalidOperationException("The database of the organization is down.");
            }

            if (code == "HANGS")
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None);
            }

            return new HashSet<string>(["documents.view"], StringComparer.Ordinal);
        }

        /// <inheritdoc />
        public Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetEffectivePermissionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
            => throw new NotSupportedException("The tests ask about one person at a time.");
    }

    /// <summary>
    /// Calls back right before every save (what another request does in between).
    /// </summary>
    /// <param name="saving">The callback.</param>
    private sealed class BeforeSaving(Func<Task> saving) : SaveChangesInterceptor
    {
        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await saving();
            return result;
        }
    }

    /// <summary>
    /// Calls back whenever an entity is materialized (a read under way).
    /// </summary>
    /// <param name="materialized">The callback.</param>
    private sealed class OnMaterialized(Action materialized) : IMaterializationInterceptor
    {
        /// <inheritdoc />
        public object InitializedInstance(MaterializationInterceptionData materializationData, object entity)
        {
            materialized();
            return entity;
        }
    }
}
