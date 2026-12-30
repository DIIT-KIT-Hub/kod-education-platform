using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Profile.Commands.EndSession;
using ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;
using ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;
using ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;
using ODC.Modules.Identity.Profile.Queries.ListSessions;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Profile;

/// <summary>
/// The person's list of active sign-ins and the end of one of them (review JWT-N1, OWASP ASVS 5.0 §7.5.2).
/// </summary>
public sealed class ActiveSessionsTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The security stamp of the accounts.
    /// </summary>
    private const string Stamp = "STAMP";

    /// <summary>
    /// The cabinet with its people.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The sign-ins whose live connections were closed.
    /// </summary>
    private readonly ClosedSignIns _live = new();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Initializes a new instance of the <see cref="ActiveSessionsTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public ActiveSessionsTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _world.EmployeeA.SecurityStamp = Stamp;
        _world.EmployeeB.SecurityStamp = Stamp;
        _world.Master.SaveChanges();
    }

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_list_holds_the_persons_own_sign_ins_that_stand_the_latest_activity_first()
    {
        SignIn(_world.EmployeeA, "former stamp", stamp: "FORMER");
        SignIn(_world.EmployeeA, "expired", hours: 0);
        SignIn(_world.EmployeeB, "stranger");
        var laptop = SignIn(_world.EmployeeA, "laptop", persistent: true);
        _clock.Advance(TimeSpan.FromMinutes(5));
        var phone = SignIn(_world.EmployeeA, "phone");

        var sessions = (await As(_world.EmployeeA).SendAsync(new ListSessionsQuery(laptop))).Ok();

        Assert.Equal([phone, laptop], sessions.Select(static s => s.Id));
        Assert.Equal([false, true], sessions.Select(static s => s.IsCurrent));
        Assert.Equal([false, true], sessions.Select(static s => s.IsPersistent));
        var first = sessions[0];
        Assert.Equal(("phone", "192.0.2.10"), (first.UserAgent, first.IpAddress));
        Assert.Equal(first.CreatedAt + new SessionLifetimeOptions().AbsoluteLifetime, first.AbsoluteExpiresAt);
    }

    [Fact]
    public async Task Another_sign_in_is_ended_with_its_live_connections_and_audited()
    {
        var laptop = SignIn(_world.EmployeeA, "laptop");
        var phone = SignIn(_world.EmployeeA, "phone");

        var result = await As(_world.EmployeeA).SendAsync(new EndSessionCommand(phone, laptop));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal([laptop], await StoredAsync());
        Assert.Equal([phone], _live.Closed);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.SessionRevoked, entry.Action);
        Assert.Contains("Власник завершив свій вхід", entry.Details, StringComparison.Ordinal);

        // Ended already: there is nothing more to end.
        Assert.Equal(ErrorType.NotFound, (await As(_world.EmployeeA).SendAsync(new EndSessionCommand(phone, laptop))).Failure());
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task Neither_another_persons_sign_in_nor_the_current_one_is_ended()
    {
        var own = SignIn(_world.EmployeeA, "laptop");
        var foreign = SignIn(_world.EmployeeB, "stranger");

        Assert.Equal(ErrorType.NotFound, (await As(_world.EmployeeA).SendAsync(new EndSessionCommand(foreign, own))).Failure());
        Assert.Equal(EndSessionHandler.CurrentSessionCode, (await As(_world.EmployeeA).SendAsync(new EndSessionCommand(own, own))).Error?.Code);

        Assert.Equal(2, (await StoredAsync()).Count);
        Assert.Empty(_live.Closed);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_sign_in_is_not_ended_without_a_fresh_confirmation()
    {
        var laptop = SignIn(_world.EmployeeA, "laptop");
        var phone = SignIn(_world.EmployeeA, "phone");

        var result = await As(_world.EmployeeA, confirmed: false).SendAsync(new EndSessionCommand(phone, laptop));

        Assert.Equal("step_up_required", result.Error?.Code);
        Assert.Equal(2, (await StoredAsync()).Count);
    }

    [Fact]
    public async Task A_sign_in_on_a_new_device_ends_none_of_an_earlier_one_for_a_day()
    {
        var laptop = SignIn(_world.EmployeeA, "laptop", hours: 48, deviceSince: Ago(days: 30));
        var stranger = SignIn(_world.EmployeeA, "stranger", hours: 48, deviceSince: Ago(days: 0));
        _clock.Advance(TimeSpan.FromMinutes(1));
        var phone = SignIn(_world.EmployeeA, "phone", hours: 48, deviceSince: Ago(days: 0));

        var refused = await As(_world.EmployeeA, current: stranger).SendAsync(new EndSessionCommand(laptop, stranger));

        Assert.Equal((FreshSignIns.RefusalCode, ErrorType.Forbidden), (refused.Error?.Code, refused.Error?.Type));
        Assert.Contains("24 грудня, 11:00", refused.Error?.Message, StringComparison.Ordinal);
        var seen = (await As(_world.EmployeeA, current: stranger).SendAsync(new ListSessionsQuery(stranger))).Ok().ToDictionary(static s => s.Id);
        Assert.Equal((false, false, true), (seen[laptop].CanEnd, seen[stranger].CanEnd, seen[phone].CanEnd));
        Assert.Equal(Ago(days: 0).AddMinutes(-1).AddHours(24), seen[stranger].FreshUntil);
        Assert.Null(seen[laptop].FreshUntil);
        Assert.Equal(3, (await StoredAsync()).Count);

        // A newer one is the older one's to end, and the owner's own device ends the stranger at once.
        Assert.True((await As(_world.EmployeeA, current: stranger).SendAsync(new EndSessionCommand(phone, stranger))).IsSuccess);
        Assert.True((await As(_world.EmployeeA, current: laptop).SendAsync(new EndSessionCommand(stranger, laptop))).IsSuccess);
        Assert.Equal([laptop], await StoredAsync());
    }

    [Fact]
    public async Task Nor_does_it_end_them_all_or_by_a_new_password_or_authenticator()
    {
        SignIn(_world.EmployeeA, "laptop", deviceSince: Ago(days: 30));
        var stranger = SignIn(_world.EmployeeA, "stranger", deviceSince: Ago(days: 0));
        _world.EmployeeA.TwoFactorEnabled = true;
        _world.Master.SaveChanges();
        var identity = new ScriptedIdentity(_world.Master);
        var services = As(_world.EmployeeA, current: stranger, configure: identity.Register);

        Error?[] refusals =
        [
            (await services.SendAsync(new SignOutEverywhereCommand())).Error,
            (await services.SendAsync(new ChangePasswordCommand("Old-password-1", "New-password-2"))).Error,
            (await services.SendAsync(new StartReplacingAuthenticatorCommand("123456"))).Error,
            (await services.SendAsync(new ReplaceAuthenticatorCommand("draft", "123456"))).Error,
        ];

        Assert.All(refusals, static e => Assert.Equal(FreshSignIns.RefusalCode, e?.Code));
        Assert.Empty(identity.Calls);
    }

    [Fact]
    public async Task The_protection_ends_with_the_day_with_the_earlier_sign_in_and_with_the_setting()
    {
        var fresh = SignIn(_world.EmployeeA, "fresh", hours: 48, deviceSince: Ago(days: 0));
        var before = SignIn(_world.EmployeeA, "begun before the column", hours: 2);
        var expired = SignIn(_world.EmployeeA, "expired", hours: 0, deviceSince: Ago(days: 30));
        var former = SignIn(_world.EmployeeA, "former stamp", stamp: "FORMER", deviceSince: Ago(days: 30));
        SignIn(_world.EmployeeB, "somebody else", deviceSince: Ago(days: 30));

        Assert.Equal(FreshSignIns.RefusalCode, (await RefusalAsync())?.Code);
        Assert.Null(await RefusalAsync(expired));
        Assert.Null(await RefusalAsync(former));
        Assert.Null(await RefusalAsync(null, period: TimeSpan.Zero));

        // The earlier sign-in ran out: nobody is left to protect.
        _clock.Advance(TimeSpan.FromHours(3));
        Assert.Null(await RefusalAsync());
        var laptop = SignIn(_world.EmployeeA, "laptop", hours: 48, deviceSince: Ago(days: 30));
        Assert.Equal(FreshSignIns.RefusalCode, (await RefusalAsync(laptop))?.Code);
        _clock.Advance(TimeSpan.FromHours(21));
        Assert.Null(await RefusalAsync(laptop));

        Task<Error?> RefusalAsync(Guid? target = null, TimeSpan? period = null)
            => As(_world.EmployeeA, current: fresh, configure: services =>
            {
                if (period is { } own)
                {
                    services.AddSingleton(Options.Create(new SessionLifetimeOptions { FreshDevicePeriod = own }));
                }
            }).Get<FreshSignIns>().FindRefusalAsync(target ?? before, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// The services of a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="confirmed">Whether they confirmed lately with a second factor.</param>
    /// <param name="current">The sign-in of the request.</param>
    /// <param name="configure">Replaces more services.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user, bool confirmed = true, Guid? current = null, Action<IServiceCollection>? configure = null) => _world.As(user, services =>
    {
        if (current is { } signIn)
        {
            var identity = new ClaimsIdentity([new Claim(AppClaimTypes.SessionId, signIn.ToString())], "test");
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } });
        }

        _audit.Register(services);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<ILiveSignIns>(_live);
        services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = confirmed });
        configure?.Invoke(services);
    });

    /// <summary>
    /// A moment some days before now.
    /// </summary>
    /// <param name="days">The days.</param>
    /// <returns>The moment.</returns>
    private DateTimeOffset Ago(int days) => _clock.GetUtcNow().AddDays(-days);

    /// <summary>
    /// Records a sign-in made now.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="userAgent">The browser.</param>
    /// <param name="stamp">The security stamp it is bound to.</param>
    /// <param name="hours">How long it lasts.</param>
    /// <param name="persistent">Whether it survives closing the browser.</param>
    /// <param name="deviceSince">When the person first signed in on that device.</param>
    /// <returns>Its identifier.</returns>
    private Guid SignIn(User user, string userAgent, string stamp = Stamp, int hours = 1, bool persistent = false, DateTimeOffset? deviceSince = null)
    {
        var now = _clock.GetUtcNow();
        var family = new RefreshTokenFamily(user.Id, [1], stamp, "mfa", persistent, now, now.AddHours(hours), "192.0.2.10", userAgent, deviceSince);
        _world.Master.RefreshTokenFamilies.Add(family);
        _world.Master.SaveChanges();
        _world.Master.Entry(family).State = EntityState.Detached;
        return family.Id;
    }

    /// <summary>
    /// The sign-ins the database holds.
    /// </summary>
    /// <returns>Their identifiers.</returns>
    private Task<List<Guid>> StoredAsync()
        => _world.Master.RefreshTokenFamilies.Select(static f => f.Id).ToListAsync(TestContext.Current.CancellationToken);

    /// <summary>
    /// Records the sign-ins whose live connections were closed.
    /// </summary>
    private sealed class ClosedSignIns : ILiveSignIns
    {
        /// <summary>
        /// Gets the sign-ins.
        /// </summary>
        public List<Guid> Closed { get; } = [];

        /// <inheritdoc />
        public void Close(Guid signInId) => Closed.Add(signInId);

        /// <inheritdoc />
        public void CloseAll(Guid userId, Guid? exceptSignInId) => throw new InvalidOperationException("Only one sign-in was ended.");
    }
}
