using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Users;
using ODC.Web.Realtime;

namespace ODC.Web.UnitTests.Realtime;

/// <summary>
/// A live connection ends with its sign-in (review PIPE-04): at once when it ended on this server, at the next check when it
/// ended on another.
/// </summary>
/// <param name="database">The test databases.</param>
public sealed class LiveSignInsTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The connections closed by the server.
    /// </summary>
    private readonly List<string> _aborted = [];

    /// <summary>
    /// The open connections of the server.
    /// </summary>
    private readonly LiveConnections _connections = new(Options.Create(new RateLimitOptions()));

    [Fact]
    public void The_connections_of_an_ended_sign_in_close_and_no_other()
    {
        var person = Guid.NewGuid();
        var ended = Guid.NewGuid();
        Open(person, ended, "first tab");
        Open(person, ended, "second tab");
        Open(person, Guid.NewGuid(), "phone");

        _connections.Close(ended);

        Assert.Equal(["first tab", "second tab"], _aborted.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_connections_of_an_account_close_but_those_of_the_sign_in_that_goes_on()
    {
        var person = Guid.NewGuid();
        var own = Guid.NewGuid();
        Open(person, own, "laptop");
        Open(person, Guid.NewGuid(), "phone");
        Open(Guid.NewGuid(), Guid.NewGuid(), "stranger");

        _connections.CloseAll(person, own);
        Assert.Equal(["phone"], _aborted);

        _connections.Remove(person, "phone");
        _connections.CloseAll(person, null);
        Assert.Equal(["phone", "laptop"], _aborted);
        _connections.CloseAll(Guid.NewGuid(), null);
        Assert.Equal(2, _aborted.Count);
    }

    [Fact]
    public void A_connection_that_closed_is_forgotten()
    {
        var person = Guid.NewGuid();
        var signIn = Guid.NewGuid();
        Open(person, signIn, "first tab");
        Open(person, signIn, "second tab");
        Assert.Equal([signIn], _connections.GetSignIns());

        _connections.Remove(person, "first tab");
        _connections.Close(signIn);
        Assert.Equal(["second tab"], _aborted);

        _connections.Remove(person, "second tab");
        Assert.Empty(_connections.GetSignIns());
    }

    [Fact]
    public async Task The_check_closes_the_connections_of_a_sign_in_ended_on_another_server()
    {
        database.Reset();
        var token = TestContext.Current.CancellationToken;
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));
        await using var services = new ServiceCollection().AddScoped(_ => new MasterDbContext(database.MasterOptions)).BuildServiceProvider();
        var user = new User("live@example.com", "Тестенко", "Тест", null) { SecurityStamp = "STAMP", PasswordHash = "hash" };
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            master.Users.Add(user);
            await master.SaveChangesAsync(token);
        }

        var store = new RefreshTokenStore(
            services.GetRequiredService<IServiceScopeFactory>(),
            new EphemeralDataProtectionProvider(),
            Options.Create(new SessionLifetimeOptions()),
            Options.Create(new JwtOptions()),
            Options.Create(new OrganizationOptions()),
            new SignInStandings(clock),
            clock,
            NullLogger<RefreshTokenStore>.Instance);
        var phone = await SignInAsync();
        Open(user.Id, await SignInAsync(), "laptop");
        Open(user.Id, phone, "phone");
        using var check = new LiveSignInCheckService(_connections, store, clock, NullLogger<LiveSignInCheckService>.Instance);

        await check.CheckAsync(token);
        Assert.Empty(_aborted);

        await store.RevokeAsync(phone);
        await check.CheckAsync(token);
        Assert.Equal(["phone"], _aborted);

        async Task<Guid> SignInAsync()
            => (await store.CreateAsync(user.Id, "STAMP", "mfa", isPersistent: false, "127.0.0.1", "tests", null, token))!.SignIn!.Id;
    }

    /// <summary>
    /// Opens a connection that records its closing.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="signIn">The sign-in.</param>
    /// <param name="connectionId">The connection.</param>
    private void Open(Guid person, Guid signIn, string connectionId)
        => Assert.True(_connections.TryAdd(person, signIn, connectionId, () => _aborted.Add(connectionId)));
}
