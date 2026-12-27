using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Organizations.Maintenance.Commands.BeginMaintenanceBypass;
using ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;
using ODC.Modules.Organizations.Maintenance.Commands.EndMaintenance;
using ODC.Modules.Organizations.Maintenance.Commands.EndMaintenanceBypass;
using ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;
using ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;
using ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;
using ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.UnitTests.Maintenance;

/// <summary>
/// The maintenance of the cabinet as a platform administrator plans, changes and ends it, and as everybody is told of it.
/// </summary>
public sealed class MaintenanceSliceTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with two organizations.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The clock of the slices.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 28, 18, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// What the open pages were told.
    /// </summary>
    private readonly RecordingLive _live = new();

    /// <summary>
    /// The audit entries.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Whether the person confirmed it is them.
    /// </summary>
    private readonly ScriptedStepUp _stepUp = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="MaintenanceSliceTests"/> class on emptied databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public MaintenanceSliceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        _database = database;
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the moment of the clock.
    /// </summary>
    private DateTimeOffset Now => _clock.GetUtcNow();

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_maintenance_begun_now_is_audited_told_to_the_pages_and_known_to_the_process()
    {
        var admin = As(_world.Admin);

        var id = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok();

        Assert.Equal([AuditActions.MaintenanceScheduled, AuditActions.MaintenanceStarted], _audit.Actions());
        Assert.Equal(["MaintenanceChanged"], _live.Methods);
        var state = admin.Get<MaintenanceState>();
        Assert.Equal((id, MaintenancePhase.ReadOnly), (state.Snapshot.WindowId, state.Phase));
        var window = await FindAsync(id);
        Assert.Equal((_world.Admin.Id, Now, 1, true), (window.CreatedById, window.StartsAt, window.Revision, window.IsOpen));
    }

    [Fact]
    public async Task Only_one_maintenance_is_open_at_a_time()
    {
        var admin = As(_world.Admin);
        (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok();

        var second = await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()));

        Assert.False(second.IsSuccess);
        Assert.Equal((ErrorType.Conflict, "maintenance_exists"), (second.Error.Type, second.Error.Code));
    }

    [Fact]
    public async Task A_plan_the_rules_refuse_is_a_validation_error()
    {
        var admin = As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan() with { EndsAt = Now.AddHours(-1) }))).Failure());
        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan() with { EndsAt = Now.AddHours(100) }))).Failure());
        Assert.Empty(_audit.Actions());
    }

    [Fact]
    public async Task A_change_names_the_revision_it_was_made_from()
    {
        var admin = As(_world.Admin);
        var id = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok();
        var full = Plan() with { Mode = MaintenanceMode.Full };

        Assert.True((await admin.SendAsync(new ChangeMaintenanceCommand(id, full, 1))).IsSuccess);
        var stale = await admin.SendAsync(new ChangeMaintenanceCommand(id, Plan(), 1));

        Assert.False(stale.IsSuccess);
        Assert.Equal("concurrency", stale.Error.Code);
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new ChangeMaintenanceCommand(Guid.NewGuid(), full, 1))).Failure());
        var window = await FindAsync(id);
        Assert.Equal((MaintenanceMode.Full, 2), (window.Mode, window.Revision));
        Assert.Contains(AuditActions.MaintenanceChanged, _audit.Actions());
    }

    [Fact]
    public async Task Ending_completes_a_running_maintenance_and_calls_off_a_planned_one()
    {
        var admin = As(_world.Admin);
        var running = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok();
        Assert.True((await admin.SendAsync(new EndMaintenanceCommand(running))).IsSuccess);
        var planned = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan(Now.AddDays(1))))).Ok();
        Assert.True((await admin.SendAsync(new EndMaintenanceCommand(planned))).IsSuccess);

        Assert.Equal((MaintenanceOutcome.Completed, _world.Admin.Id), Ending(await FindAsync(running)));
        Assert.Equal((MaintenanceOutcome.Cancelled, _world.Admin.Id), Ending(await FindAsync(planned)));
        Assert.Equal(
            [AuditActions.MaintenanceScheduled, AuditActions.MaintenanceStarted, AuditActions.MaintenanceEnded, AuditActions.MaintenanceScheduled, AuditActions.MaintenanceCancelled],
            _audit.Actions());
        Assert.Equal(MaintenancePhase.None, admin.Get<MaintenanceState>().Phase);

        var again = await admin.SendAsync(new EndMaintenanceCommand(running));
        Assert.False(again.IsSuccess);
        Assert.Equal("maintenance_ended", again.Error.Code);
        var changed = await admin.SendAsync(new ChangeMaintenanceCommand(running, Plan(), 2));
        Assert.False(changed.IsSuccess);
        Assert.Equal("maintenance_ended", changed.Error.Code);
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new EndMaintenanceCommand(Guid.NewGuid()))).Failure());
    }

    [Fact]
    public async Task Only_a_platform_administrator_manages_the_maintenance()
    {
        var steward = As(_world.StewardA);

        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new ChangeMaintenanceCommand(Guid.NewGuid(), Plan(), 1))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new EndMaintenanceCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new BeginMaintenanceBypassCommand())).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new EndMaintenanceBypassCommand(null))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new ListMaintenanceWindowsQuery())).Failure());
        Assert.Equal(ErrorType.Forbidden, (await steward.SendAsync(new GetMaintenanceLimitsQuery())).Failure());
    }

    [Fact]
    public async Task What_closes_or_opens_the_cabinet_needs_a_fresh_confirmation_and_giving_the_bypass_up_does_not()
    {
        var admin = As(_world.Admin);
        _stepUp.Confirmed = false;

        var scheduled = await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()));
        Assert.False(scheduled.IsSuccess);
        Assert.Equal("step_up_required", scheduled.Error.Code);
        Assert.Equal(ErrorType.Forbidden, (await admin.SendAsync(new ChangeMaintenanceCommand(Guid.NewGuid(), Plan(), 1))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await admin.SendAsync(new EndMaintenanceCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await admin.SendAsync(new BeginMaintenanceBypassCommand())).Failure());
        Assert.True((await admin.SendAsync(new EndMaintenanceBypassCommand(null))).IsSuccess);
    }

    [Fact]
    public async Task Anybody_is_told_of_an_announced_maintenance_and_only_an_administrator_that_they_manage_it()
    {
        var id = (await As(_world.Admin).SendAsync(new ScheduleMaintenanceCommand(Plan() with { MessageUk = "Оновлюємо кабінет" }))).Ok();

        foreach (var (services, manages) in new[] { (As(_world.Admin), true), (As(_world.EmployeeA), false), (As(_world.EmployeeA, isAnonymous: true), false) })
        {
            await services.Get<MaintenanceState>().RefreshAsync(TestContext.Current.CancellationToken);
            var status = (await services.SendAsync(new GetMaintenanceStatusQuery(Bypass: false))).Ok();
            Assert.Equal((Now, MaintenancePhase.ReadOnly, manages, false), (status.Now, status.Phase, status.CanManage, status.Bypass));
            Assert.Equal((id, "Оновлюємо кабінет"), (status.Window?.Id, status.Window?.Message));
        }

        Assert.True((await As(_world.Admin).SendAsync(new GetMaintenanceStatusQuery(Bypass: true))).Ok().Bypass);
    }

    [Fact]
    public async Task A_maintenance_not_announced_yet_shows_only_in_the_administrators_list()
    {
        var admin = As(_world.Admin);
        var id = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan(Now.AddDays(2)) with { AnnouncedFrom = Now.AddDays(1) }))).Ok();

        var hidden = (await admin.SendAsync(new GetMaintenanceStatusQuery(Bypass: false))).Ok();
        Assert.Equal(MaintenancePhase.None, hidden.Phase);
        Assert.Null(hidden.Window);
        var listed = Assert.Single((await admin.SendAsync(new ListMaintenanceWindowsQuery())).Ok().Items);
        Assert.Equal((id, true, MaintenancePhase.None), (listed.Id, listed.IsOpen, listed.Phase));

        _clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(MaintenancePhase.Announced, (await admin.SendAsync(new GetMaintenanceStatusQuery(Bypass: false))).Ok().Phase);
    }

    [Fact]
    public async Task The_list_begins_with_the_open_one_and_names_the_administrators()
    {
        var token = TestContext.Current.CancellationToken;
        Guid older;
        Guid calledOff;
        await using (var master = new MasterDbContext(_database.MasterOptions))
        {
            // The operator's, ended days ago, and one planned further ahead than the open one but called off.
            var past = Closed(Now.AddDays(-3), Now.AddDays(-3), null);
            var cancelled = Closed(Now.AddDays(-1), Now.AddDays(10), _world.Admin.Id);
            master.MaintenanceWindows.AddRange(past, cancelled);
            await master.SaveChangesAsync(token);
            (older, calledOff) = (past.Id, cancelled.Id);
        }

        var admin = As(_world.Admin);
        var open = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok();
        _clock.Advance(TimeSpan.FromHours(3));

        var page = (await admin.SendAsync(new ListMaintenanceWindowsQuery())).Ok();

        Assert.Equal(3, page.TotalCount);
        Assert.Equal([open, calledOff, older], page.Items.Select(static w => w.Id));
        Assert.Equal((MaintenancePhase.ReadOnly, true, _world.Admin.FullName), (page.Items[0].Phase, page.Items[0].Overrun, page.Items[0].CreatedBy));
        Assert.Equal((MaintenancePhase.None, false, MaintenanceOutcome.Cancelled, _world.Admin.FullName), (page.Items[1].Phase, page.Items[1].Overrun, page.Items[1].Outcome, page.Items[1].EndedBy));
        Assert.Null(page.Items[2].CreatedBy);
        Assert.Null(page.Items[2].EndedBy);
        Assert.Equal(calledOff, Assert.Single((await admin.SendAsync(new ListMaintenanceWindowsQuery { Page = 2, PageSize = 1 })).Ok().Items).Id);
    }

    [Fact]
    public async Task The_list_is_sorted_by_every_column_and_an_open_one_has_no_end()
    {
        var token = TestContext.Current.CancellationToken;
        Dictionary<Guid, char> letters;
        await using (var master = new MasterDbContext(_database.MasterOptions))
        {
            // P: the operator's, closed, three days ago. C: the administrator's, ten days ahead, called off yesterday. S: a
            // steward's, read-only, two days ago, ended by an employee: the names differ from the administrator's.
            var past = Closed(Now.AddDays(-3), Now.AddDays(-3), null);
            var cancelled = Closed(Now.AddDays(-1), Now.AddDays(10), _world.Admin.Id);
            var start = Now.AddDays(-2);
            var stewards = new MaintenanceWindow(MaintenanceMode.ReadOnly, start, start.AddHours(2), start, false, null, null, _world.StewardA.Id, start, TimeSpan.FromHours(72));
            stewards.End(start.AddMinutes(30), _world.EmployeeA.Id);
            master.MaintenanceWindows.AddRange(past, cancelled, stewards);
            await master.SaveChangesAsync(token);
            letters = new() { [past.Id] = 'P', [cancelled.Id] = 'C', [stewards.Id] = 'S' };
        }

        // O: the open one, read-only, begun now by the administrator.
        letters[(await As(_world.Admin).SendAsync(new ScheduleMaintenanceCommand(Plan()))).Ok()] = 'O';

        Assert.Equal("PSOC", await SortedAsync("planned", descending: false));
        Assert.Equal("COSP", await SortedAsync("planned", descending: true));
        Assert.Equal("OSCP", await SortedAsync("mode", descending: false));
        Assert.Equal("CPOS", await SortedAsync("mode", descending: true));
        Assert.Equal("PSCO", await SortedAsync("ended", descending: false));
        Assert.Equal("CSPO", await SortedAsync("ended", descending: true));
        Assert.Equal("OSPC", await SortedAsync("outcome", descending: false));
        Assert.Equal("CSPO", await SortedAsync("outcome", descending: true));
        Assert.Equal("PCOS", await SortedAsync("createdBy", descending: false));
        Assert.Equal("SCOP", await SortedAsync("createdBy", descending: true));
        Assert.Equal("OPCS", await SortedAsync("endedBy", descending: false));
        Assert.Equal("SCOP", await SortedAsync("endedBy", descending: true));

        // A key the list does not know is the usual order.
        Assert.Equal("OCSP", await SortedAsync("revision", descending: true));

        async Task<string> SortedAsync(string sortBy, bool descending)
        {
            var page = (await As(_world.Admin).SendAsync(new ListMaintenanceWindowsQuery { SortBy = sortBy, Descending = descending })).Ok();
            return string.Concat(page.Items.Select(w => letters[w.Id]));
        }
    }

    [Fact]
    public async Task The_limits_are_those_of_the_settings()
        => Assert.Equal(new MaintenanceLimitsDto(72, 90), (await As(_world.Admin).SendAsync(new GetMaintenanceLimitsQuery())).Ok());

    [Fact]
    public async Task The_bypass_begins_only_during_a_maintenance_and_both_its_ends_are_audited()
    {
        var admin = As(_world.Admin);
        var none = await admin.SendAsync(new BeginMaintenanceBypassCommand());
        Assert.False(none.IsSuccess);
        Assert.Equal((ErrorType.Conflict, "maintenance_not_active"), (none.Error.Type, none.Error.Code));

        var id = (await admin.SendAsync(new ScheduleMaintenanceCommand(Plan(Now.AddHours(1))))).Ok();
        var announced = await admin.SendAsync(new BeginMaintenanceBypassCommand());
        Assert.False(announced.IsSuccess);
        Assert.Equal("maintenance_not_active", announced.Error.Code);

        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(id, (await admin.SendAsync(new BeginMaintenanceBypassCommand())).Ok());
        Assert.True((await admin.SendAsync(new EndMaintenanceBypassCommand(id))).IsSuccess);
        Assert.True((await admin.SendAsync(new EndMaintenanceBypassCommand(null))).IsSuccess);

        Assert.Equal([AuditActions.MaintenanceScheduled, AuditActions.MaintenanceBypassStarted, AuditActions.MaintenanceBypassEnded], _audit.Actions());
    }

    [Fact]
    public void The_moments_of_a_request_become_utc()
    {
        var kyiv = new DateTimeOffset(2026, 12, 28, 22, 0, 0, TimeSpan.FromHours(2));

        var planned = new MaintenanceRequestDto(MaintenanceMode.Full, kyiv, kyiv.AddHours(2), kyiv.AddHours(-1), true, "Так", null).ToPlan();
        var changed = new ChangeMaintenanceDto(MaintenanceMode.Full, kyiv, kyiv.AddHours(2), kyiv.AddHours(-1), true, "Так", null, 3).ToPlan();

        Assert.Equal(planned, changed);
        Assert.Equal((kyiv, TimeSpan.Zero), (planned.StartsAt!.Value, planned.StartsAt.Value.Offset));
        Assert.Equal(TimeSpan.Zero, planned.EndsAt.Offset);
        Assert.Equal(TimeSpan.Zero, planned.AnnouncedFrom!.Value.Offset);
    }

    /// <summary>
    /// A window that is over.
    /// </summary>
    /// <param name="plannedAt">When it was planned; it ended an hour later.</param>
    /// <param name="startsAt">Its planned start.</param>
    /// <param name="administrator">Who planned and ended it; nobody for the operator.</param>
    /// <returns>The window.</returns>
    private static MaintenanceWindow Closed(DateTimeOffset plannedAt, DateTimeOffset startsAt, Guid? administrator)
    {
        var window = new MaintenanceWindow(MaintenanceMode.Full, startsAt, startsAt.AddHours(2), plannedAt, false, null, null, administrator, plannedAt, TimeSpan.FromHours(72));
        window.End(plannedAt.AddHours(1), administrator);
        return window;
    }

    /// <summary>
    /// How a window ended.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The outcome and who ended it.</returns>
    private static (MaintenanceOutcome? Outcome, Guid? EndedBy) Ending(MaintenanceWindow window) => (window.Outcome, window.EndedById);

    /// <summary>
    /// A plan of two hours that leaves the cabinet readable.
    /// </summary>
    /// <param name="startsAt">The start; nothing: now.</param>
    /// <returns>The plan.</returns>
    private MaintenancePlan Plan(DateTimeOffset? startsAt = null)
        => new(MaintenanceMode.ReadOnly, startsAt, (startsAt ?? Now).AddHours(2), null, false, null, null);

    /// <summary>
    /// Reads a window as the database keeps it.
    /// </summary>
    /// <param name="id">The window.</param>
    /// <returns>What the database holds of it.</returns>
    private async Task<MaintenanceWindow> FindAsync(Guid id)
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        return await master.MaintenanceWindows.AsNoTracking().SingleAsync(w => w.Id == id, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Builds the services of a user with those of the maintenance.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="isAnonymous">Whether nobody is signed in.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user, bool isAnonymous = false)
        => _world.As(user, services =>
        {
            _audit.Register(services);
            services.AddSingleton<TimeProvider>(_clock);
            services.AddSingleton<IStepUp>(_stepUp);
            services.AddSingleton<ILiveMessages>(_live);
            services.AddSingleton(Options.Create(new MaintenanceOptions()));
            services.AddSingleton<MaintenanceState>();
            services.AddScoped<MaintenanceAdministration>();
            if (isAnonymous)
            {
                services.AddSingleton<ICurrentUser, Nobody>();
            }
        });

    /// <summary>
    /// A request without a sign-in.
    /// </summary>
    private sealed class Nobody : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => false;

        /// <inheritdoc />
        public Guid? Id => null;

        /// <inheritdoc />
        public string? DisplayName => null;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }

    /// <summary>
    /// Records what the open pages are told.
    /// </summary>
    private sealed class RecordingLive : ILiveMessages
    {
        /// <summary>
        /// Gets the methods sent to everyone.
        /// </summary>
        public List<string> Methods { get; } = [];

        /// <inheritdoc />
        public void Send(IReadOnlyCollection<Guid> users, string method, params object?[] arguments)
            => throw new InvalidOperationException("A maintenance is told to every page, not to people.");

        /// <inheritdoc />
        public void SendToEveryone(string method, params object?[] arguments) => Methods.Add(method);
    }
}
