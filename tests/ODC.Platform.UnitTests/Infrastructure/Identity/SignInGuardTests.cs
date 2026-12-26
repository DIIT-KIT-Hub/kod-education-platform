using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// The guards of the sign-in shared by every server, on PostgreSQL: the wrong passwords of an address or a known device
/// reserved atomically before the password is hashed (review R1-T01), and the single use of a pending sign-in's
/// <c>2fa+jwt</c> token (review I1) — both under parallel requests.
/// </summary>
public sealed class SignInGuardTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The limits of the tests: the defaults of an address.
    /// </summary>
    private static readonly SignInGuardLimits Limits = new(30, TimeSpan.FromHours(1), TimeSpan.FromMinutes(15));

    /// <summary>
    /// The clock of the test.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInGuardTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public SignInGuardTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        var services = new ServiceCollection();
        services.AddDbContext<MasterDbContext>(options => database.UseMaster(options));
        services.AddSingleton<TimeProvider>(_clock);
        services.Configure<JwtOptions>(static options => options.ClockSkew = TimeSpan.FromSeconds(30));
        services.AddSingleton<SignInGuardStore>();
        services.AddSingleton<TwoFactorRedemptions>();
        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// Gets the guards.
    /// </summary>
    private SignInGuardStore Guards => _services.GetRequiredService<SignInGuardStore>();

    /// <summary>
    /// Gets the redemptions.
    /// </summary>
    private TwoFactorRedemptions Redemptions => _services.GetRequiredService<TwoFactorRedemptions>();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services.DisposeAsync();

    [Fact]
    public async Task Parallel_wrong_passwords_never_pass_the_threshold_together()
    {
        // R1-T01: 80 attempts at once from everywhere; exactly the threshold may hash a password, the one that reaches it
        // locks, every other one is refused before any work.
        var key = SignInGuardStore.AddressKey("RACE@EXAMPLE.COM");
        var reservations = await Task.WhenAll(Enumerable.Range(0, 80).Select(_ => Task.Run(() => Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken))));

        Assert.Equal(Limits.Threshold, reservations.Count(static r => r.Allowed));
        Assert.Single(reservations, static r => r.Locks);
        Assert.Equal(_clock.GetUtcNow() + Limits.Lockout, await Guards.LockedUntilAsync(key, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task After_a_lock_a_guesser_gets_one_try_per_lock_and_the_window_starts_again_with_it()
    {
        var key = SignInGuardStore.AddressKey("LOCKED@EXAMPLE.COM");
        for (var i = 1; i <= Limits.Threshold; i++)
        {
            var reservation = await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken);
            Assert.True(reservation.Allowed);
            Assert.Equal(i == Limits.Threshold, reservation.Locks);
        }

        Assert.False((await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken)).Allowed);

        // The lock ends: one more wrong password locks again, and the hour is counted from it.
        for (var round = 0; round < 3; round++)
        {
            _clock.Advance(Limits.Lockout);
            Assert.True((await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken)).Locks);
            Assert.False((await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken)).Allowed);
        }

        // An hour without an attempt: counting starts over.
        _clock.Advance(Limits.Window + TimeSpan.FromSeconds(1));
        var fresh = await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken);
        Assert.True(fresh.Allowed);
        Assert.Equal(1, fresh.Failures);
        Assert.False(fresh.Locks);
    }

    [Fact]
    public async Task The_right_password_takes_its_reservation_and_the_lock_it_started_back()
    {
        var key = SignInGuardStore.AddressKey("OWNER@EXAMPLE.COM");
        SignInGuardReservation last = null!;
        for (var i = 0; i < Limits.Threshold; i++)
        {
            last = await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken);
        }

        Assert.True(last.Locks);
        await Guards.ReleaseAsync(last, TestContext.Current.CancellationToken);

        Assert.Null(await Guards.LockedUntilAsync(key, TestContext.Current.CancellationToken));
        var next = await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken);
        Assert.Equal(Limits.Threshold, next.Failures);
        Assert.True(next.Locks);

        // An administrator forgets it all.
        await Guards.ForgetAsync(key, TestContext.Current.CancellationToken);
        Assert.Null(await Guards.LockedUntilAsync(key, TestContext.Current.CancellationToken));
        Assert.Equal(1, (await Guards.ReserveAsync(key, Limits, TestContext.Current.CancellationToken)).Failures);
    }

    [Fact]
    public async Task Keys_are_apart_and_rows_over_are_swept()
    {
        var address = SignInGuardStore.AddressKey("APART@EXAMPLE.COM");
        var device = SignInGuardStore.DeviceKey("0123456789abcdef0123456789abcdef");
        Assert.NotEqual(address, device);
        Assert.Equal(64, address.Length);

        await Guards.ReserveAsync(address, Limits, TestContext.Current.CancellationToken);
        await Guards.ReserveAsync(device, new SignInGuardLimits(1, TimeSpan.FromHours(1), TimeSpan.FromHours(2)), TestContext.Current.CancellationToken);
        Assert.Null(await Guards.LockedUntilAsync(address, TestContext.Current.CancellationToken));
        Assert.NotNull(await Guards.LockedUntilAsync(device, TestContext.Current.CancellationToken));

        // The address's window is over, the device's lock not yet: only the address goes.
        _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        Assert.Equal(1, await Guards.CleanAsync(TestContext.Current.CancellationToken));
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(1, await Guards.CleanAsync(TestContext.Current.CancellationToken));
        await using var scope = _services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Of_parallel_requests_of_one_pending_sign_in_only_one_holds_it()
    {
        var expires = _clock.GetUtcNow().AddMinutes(10);
        var holds = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => Redemptions.HoldAsync("token-a", expires, TestContext.Current.CancellationToken))));

        Assert.Single(holds, static h => h == TwoFactorHold.Held);
        Assert.All(holds.Where(static h => h != TwoFactorHold.Held), static h => Assert.Equal(TwoFactorHold.Busy, h));

        // A wrong code gives the hold back; a hold whose request died ends with its lease.
        await Redemptions.ReleaseAsync("token-a", TestContext.Current.CancellationToken);
        Assert.Equal(TwoFactorHold.Held, await Redemptions.HoldAsync("token-a", expires, TestContext.Current.CancellationToken));
        Assert.Equal(TwoFactorHold.Busy, await Redemptions.HoldAsync("token-a", expires, TestContext.Current.CancellationToken));
        _clock.Advance(TwoFactorRedemptions.Lease);
        Assert.Equal(TwoFactorHold.Held, await Redemptions.HoldAsync("token-a", expires, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_pending_sign_in_completes_once()
    {
        var expires = _clock.GetUtcNow().AddMinutes(10);
        Assert.Equal(TwoFactorHold.Held, await Redemptions.HoldAsync("token-b", expires, TestContext.Current.CancellationToken));

        var redeemed = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Redemptions.RedeemAsync("token-b", expires, TestContext.Current.CancellationToken))));

        Assert.Single(redeemed, static r => r);
        Assert.True(await Redemptions.IsRedeemedAsync("token-b", TestContext.Current.CancellationToken));
        Assert.Equal(TwoFactorHold.Redeemed, await Redemptions.HoldAsync("token-b", expires, TestContext.Current.CancellationToken));

        // Giving a hold back never revives a redeemed token; a token never held is redeemed at once too.
        await Redemptions.ReleaseAsync("token-b", TestContext.Current.CancellationToken);
        Assert.Equal(TwoFactorHold.Redeemed, await Redemptions.HoldAsync("token-b", expires, TestContext.Current.CancellationToken));
        Assert.True(await Redemptions.RedeemAsync("token-c", expires, TestContext.Current.CancellationToken));
        Assert.False(await Redemptions.RedeemAsync("token-c", expires, TestContext.Current.CancellationToken));
        Assert.False(await Redemptions.IsRedeemedAsync("token-d", TestContext.Current.CancellationToken));

        // Remembered until the token could no longer be accepted (its expiry and the clock skew), then swept.
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(0, await Redemptions.CleanAsync(TestContext.Current.CancellationToken));
        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(2, await Redemptions.CleanAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_request_that_lost_the_completion_of_its_sign_in_is_told_so_and_issues_nothing()
    {
        // Review R1-Q05: a request whose hold had lapsed while another request completed the same sign-in failed with a
        // plain exception (500). Ending the pending sign-in now throws the typed exception the sign-in answers with 401
        // no_pending_sign_in (SignInFlow.EndPendingAsync, ApiExceptionHandler), before any session exists.
        using var folder = new TemporaryFolder();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MasterDbContext>(options => _database.UseMaster(options));
        services.AddSingleton<TimeProvider>(_clock);
        services.Configure<JwtOptions>(static options => options.ClockSkew = TimeSpan.FromSeconds(30));
        services.Configure<IdentityOptions>(static options =>
        {
            options.ClaimsIdentity.UserIdClaimType = AppClaimTypes.Subject;
            options.ClaimsIdentity.UserNameClaimType = AppClaimTypes.Name;
        });
        services.AddSingleton<IHostEnvironment>(folder.Environment);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton(static p => new JwtVerificationKeys(p.GetRequiredService<JwtSigningKey>()));
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<LogThrottle>();
        services.AddSingleton<TokenCookies>();
        services.AddSingleton<TwoFactorRedemptions>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, TwoFactorJwtHandler>(IdentityConstants.TwoFactorUserIdScheme, null);
        await using var provider = services.BuildServiceProvider();
        var tokens = provider.GetRequiredService<JwtTokenService>();
        var redemptions = provider.GetRequiredService<TwoFactorRedemptions>();

        // Another request completed the sign-in first: the one that held it before is refused, not failed.
        var (won, wonId) = await PendingAsync();
        Assert.True(await redemptions.RedeemAsync(wonId.Id, wonId.ExpiresAt, TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<PendingSignInTakenException>(() => EndAsync(won, required: true));

        // The token expired since the hold: refused alike.
        var (expired, _) = await PendingAsync();
        _clock.Advance(TimeSpan.FromHours(1));
        await Assert.ThrowsAsync<PendingSignInTakenException>(() => EndAsync(expired, required: true));

        // The request that redeems the token completes; a sign-out that completes nothing (a plain sign-out of a pending
        // sign-in someone else completed) is no failure.
        var (fresh, freshId) = await PendingAsync();
        await EndAsync(fresh, required: true);
        Assert.True(await redemptions.IsRedeemedAsync(freshId.Id, TestContext.Current.CancellationToken));
        await EndAsync(fresh, required: false);

        async Task<(string Token, PendingSignInToken Id)> PendingAsync()
        {
            var (token, _) = tokens.IssueTwoFactor([new Claim(ClaimTypes.Name, Guid.CreateVersion7().ToString())], _clock.GetUtcNow());
            var validated = await tokens.ValidateTwoFactorTokenAsync(token);
            return (token, JwtTokenService.ReadPendingToken(validated.ClaimsIdentity)!);
        }

        async Task EndAsync(string token, bool required)
        {
            await using var scope = provider.CreateAsyncScope();
            var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
            context.Request.Headers.Cookie = $"{JwtDefaults.TwoFactorCookie}={provider.GetRequiredService<TokenCookies>().Protect(JwtDefaults.TwoFactorCookie, token)}";
            if (required)
            {
                TwoFactorRedemptions.Require(context);
            }

            await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        }
    }
}
