using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Profile.Commands.EndSession;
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

    /// <summary>
    /// The services of a person.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="confirmed">Whether they confirmed lately with a second factor.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user, bool confirmed = true) => _world.As(user, services =>
    {
        _audit.Register(services);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<ILiveSignIns>(_live);
        services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = confirmed });
    });

    /// <summary>
    /// Records a sign-in made now.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="userAgent">The browser.</param>
    /// <param name="stamp">The security stamp it is bound to.</param>
    /// <param name="hours">How long it lasts.</param>
    /// <param name="persistent">Whether it survives closing the browser.</param>
    /// <returns>Its identifier.</returns>
    private Guid SignIn(User user, string userAgent, string stamp = Stamp, int hours = 1, bool persistent = false)
    {
        var now = _clock.GetUtcNow();
        var family = new RefreshTokenFamily(user.Id, [1], stamp, "mfa", persistent, now, now.AddHours(hours), "192.0.2.10", userAgent);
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
