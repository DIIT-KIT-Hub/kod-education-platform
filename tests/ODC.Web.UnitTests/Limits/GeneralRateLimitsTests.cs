using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Web.Limits;

namespace ODC.Web.UnitTests.Limits;

/// <summary>
/// The general limits of the API (audit RATE-04, RATE-08, RATE-09): who a request is counted for, what is not counted, and
/// that a page opening many requests at once waits its turn instead of being refused.
/// </summary>
public sealed class GeneralRateLimitsTests
{
    /// <summary>
    /// A client address.
    /// </summary>
    private const string Office = "203.0.113.7";

    [Fact]
    public async Task Requests_of_one_person_wait_for_a_turn_and_are_refused_only_past_the_line()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { ApiAtOnce = 2 });
        var me = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var running = new List<RateLimitLease> { await limiter.AcquireAsync(Get("/api/v1/documents", me), 1, token), await limiter.AcquireAsync(Get("/api/v1/chats", me), 1, token) };
        Assert.All(running, static lease => Assert.True(lease.IsAcquired));

        // The next ten wait; the eleventh finds the line full.
        var waiting = Enumerable.Range(0, 10).Select(_ => limiter.AcquireAsync(Get("/api/v1/news", me), 1, token).AsTask()).ToList();
        Assert.All(waiting, static wait => Assert.False(wait.IsCompleted));
        using (var refused = await limiter.AcquireAsync(Get("/api/v1/news", me), 1, token))
        {
            Assert.False(refused.IsAcquired);
        }

        // Somebody else, a download and the live connection are not held back.
        using (var colleague = await limiter.AcquireAsync(Get("/api/v1/news", Guid.NewGuid()), 1, token))
        using (var download = await limiter.AcquireAsync(Get("/api/v1/documents/1/file", me, new LongAnswerAttribute()), 1, token))
        using (var live = await limiter.AcquireAsync(Get("/api/v1/live", me), 1, token))
        {
            Assert.True(colleague.IsAcquired && download.IsAcquired && live.IsAcquired);
        }

        running.ForEach(static lease => lease.Dispose());
        foreach (var wait in waiting)
        {
            using var lease = await wait;
            Assert.True(lease.IsAcquired);
        }
    }

    [Fact]
    public async Task The_requests_of_a_minute_come_back_little_by_little()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Api = 24 });
        var me = Guid.NewGuid();
        Assert.Equal(24, Passed(limiter, () => Get("/api/v1/documents", me), 30));

        using var refused = limiter.AttemptAcquire(Get("/api/v1/documents", me));

        // A twelfth of the minute, not the whole of it.
        Assert.True(refused.TryGetMetadata(MetadataName.RetryAfter, out var after));
        Assert.InRange(after, TimeSpan.Zero, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Fifty_decisions_one_after_another_pass_with_the_usual_settings_and_a_flood_at_once_does_not()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions());
        var me = Guid.NewGuid();

        // As many requests as fifty documents take beside the messages to the providers: the card, the turn, the file, the
        // signed version and the signature or the decision.
        Assert.Equal(50 * 5, Passed(limiter, () => Post("/api/v1/documents/1/approval", me, Office), 50 * 5));

        var person = Guid.NewGuid();
        var atOnce = Enumerable.Range(0, 50).Select(_ => limiter.AttemptAcquire(Post("/api/v1/documents/1/approval", person, Office))).ToList();
        Assert.Equal(new RateLimitOptions().ApiAtOnce, atOnce.Count(static lease => lease.IsAcquired));
        atOnce.ForEach(static lease => lease.Dispose());
    }

    [Fact]
    public async Task An_office_behind_one_address_shares_no_limit_of_passwords_once_signed_in()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Account = 3, AnonymousAccount = 5 });

        Assert.Equal(3, Passed(limiter, Same(Guid.NewGuid()), 10));
        Assert.Equal(3, Passed(limiter, Same(Guid.NewGuid()), 10));

        // Before the sign-in each step of it counts apart: a flood of passwords leaves the second factor of the others alone.
        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/login", null, Office), 10));
        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/login/two-factor", null, Office), 10));
        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/login/passkey", null, Office), 10));
        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/activation", null, Office), 10));

        static Func<HttpContext> Same(Guid person) => () => Post("/api/v1/auth/password", person, Office);
    }

    [Fact]
    public async Task The_renewals_without_a_cookie_have_a_limit_of_their_own_apart_from_the_passwords_and_the_requests()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Api = 3, AnonymousRenewals = 6, AnonymousAccount = 2 });

        Assert.Equal(6, Passed(limiter, static () => Post("/api/v1/auth/session/renewal", null, Office), 10));
        Assert.Equal(2, Passed(limiter, static () => Post("/api/v1/auth/login", null, Office), 10));
        Assert.Equal(3, Passed(limiter, static () => Get("/api/v1/auth/context", null), 10));
    }

    [Fact]
    public async Task Review13_R1_a_renewal_is_counted_for_its_cookie_and_not_for_the_address_of_the_office()
    {
        // R1-D04, R4-D03: a flood from one address kept every bound sign-in behind it from renewing.
        var cookies = Cookies();
        using var services = new ServiceCollection().AddSingleton(cookies).BuildServiceProvider();
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Account = 3, AnonymousRenewals = 2 });
        var signIn = Guid.CreateVersion7();
        var current = CookieOf(cookies, signIn, generation: 7);

        // No cookie, one nobody of the cabinet wrote and the token of another cookie count for the address together.
        var foreign = cookies.Protect(JwtDefaults.AccessTokenCookie, RefreshToken.Format(RefreshToken.NewKey(), signIn, 7));
        Assert.Equal(1, Passed(limiter, () => Renewal(services, null, Office), 1));
        Assert.Equal(1, Passed(limiter, () => Renewal(services, "made-up", Office), 1));
        Assert.Equal(0, Passed(limiter, () => Renewal(services, foreign, Office), 5));

        // The sign-ins of the office renew all the same, each with a limit of its own.
        Assert.Equal(3, Passed(limiter, () => Renewal(services, current, Office), 10));
        Assert.Equal(10, Passed(limiter, () => Renewal(services, CookieOf(cookies, Guid.CreateVersion7(), generation: 0), Office), 10));
    }

    [Fact]
    public async Task Review13_R1_whoever_holds_an_old_cookie_does_not_use_up_the_renewals_of_the_browser()
    {
        // R1-D03: a limit for the sign-in alone would let the holder of a copied cookie put the person's browser off.
        var cookies = Cookies();
        using var services = new ServiceCollection().AddSingleton(cookies).BuildServiceProvider();
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Account = 3, AnonymousRenewals = 2 });
        var signIn = Guid.CreateVersion7();
        var stale = CookieOf(cookies, signIn, generation: 1);
        var current = CookieOf(cookies, signIn, generation: 7);

        // An older one behind the same address, and a copy of the current one elsewhere: a new network of IPv6 every time too.
        Assert.Equal(3, Passed(limiter, () => Renewal(services, stale, Office), 10));
        Assert.Equal(3, Passed(limiter, () => Renewal(services, current, "198.51.100.9"), 10));
        var network = 0;
        Assert.Equal(20, Passed(limiter, () => Renewal(services, current, $"2001:db8:1:{network++:x}::1"), 20));

        Assert.Equal(3, Passed(limiter, () => Renewal(services, current, Office), 10));
    }

    [Fact]
    public async Task Signing_out_is_never_refused_with_the_passwords()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Account = 1, AnonymousAccount = 1 });
        var me = Guid.NewGuid();
        Assert.Equal(1, Passed(limiter, () => Post("/api/v1/auth/password", me, Office), 5));

        Assert.Equal(20, Passed(limiter, () => Post("/api/v1/auth/logout", me, Office), 20));
        Assert.Equal(20, Passed(limiter, static () => Post("/api/v1/auth/logout", null, Office), 20));
    }

    [Fact]
    public async Task A_subscriber_who_changes_ipv6_networks_meets_the_limits_of_the_wider_ones()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { AnonymousAccount = 2, Activation = 2 });

        // A fresh /64 for every request: three times the limit within a /56, ten times within a /48.
        var network = 0;
        Assert.Equal(6, Passed(limiter, () => Post("/api/v1/auth/login", null, $"2001:db8:1:{network++ % 256:x}::1"), 50));
        network = 256;
        Assert.Equal(20 - 6, Passed(limiter, () => Post("/api/v1/auth/login", null, $"2001:db8:1:{(network++ * 256) % 65536:x}::1"), 50));

        // Another subscriber still has room.
        Assert.Equal(1, Passed(limiter, static () => Post("/api/v1/auth/login", null, "2001:db8:2::1"), 1));

        // The activation is counted the same way, in its own window.
        network = 0;
        Assert.Equal(6, Passed(limiter, () => Get("/api/v1/auth/activation", null, new EnableRateLimitingAttribute(RateLimitPolicies.Activation), address: $"2001:db8:3:{network++ % 256:x}::1"), 50));
    }

    [Fact]
    public async Task What_one_address_sends_past_its_own_limit_leaves_its_neighbours_the_activation()
    {
        // Review R4-C02: sixty requests of one address used up what its /56 and its /48 may ask for in ten minutes.
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Activation = 5 });

        Assert.Equal(5, Passed(limiter, static () => Activation("2001:db8:1:1::1"), 60));

        // Another client of the same /56, and one of the same /48.
        Assert.Equal(5, Passed(limiter, static () => Activation("2001:db8:1:2::1"), 60));
        Assert.Equal(5, Passed(limiter, static () => Activation("2001:db8:1:ff00::1"), 60));

        // The /56 still has its ceiling of three times the limit, and one that is full takes nothing more from the /48.
        Assert.Equal(5, Passed(limiter, static () => Activation("2001:db8:1:3::1"), 60));
        Assert.Equal(0, Passed(limiter, static () => Activation("2001:db8:1:4::1"), 60));
        Assert.Equal(5, Passed(limiter, static () => Activation("2001:db8:1:fe00::1"), 60));

        static HttpContext Activation(string address)
            => Get("/api/v1/auth/activation", null, new EnableRateLimitingAttribute(RateLimitPolicies.Activation), address: address);
    }

    [Fact]
    public async Task What_one_address_sends_past_its_own_limit_leaves_its_neighbours_the_sign_in()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { AnonymousAccount = 5 });

        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/login", null, "2001:db8:1:1::1"), 60));
        Assert.Equal(5, Passed(limiter, static () => Post("/api/v1/auth/login", null, "2001:db8:1:2::1"), 60));
    }

    [Fact]
    public async Task Expensive_reads_run_two_at_a_time()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions());
        var me = Guid.NewGuid();
        HttpContext Export() => Get("/api/v1/user-exports", me, new EnableRateLimitingAttribute(RateLimitPolicies.ExpensiveReads));

        using var first = limiter.AttemptAcquire(Export());
        using var second = limiter.AttemptAcquire(Export());
        using var third = limiter.AttemptAcquire(Export());
        using var page = limiter.AttemptAcquire(Get("/api/v1/documents", me));

        Assert.True(first.IsAcquired && second.IsAcquired && page.IsAcquired);
        Assert.False(third.IsAcquired);
    }

    [Fact]
    public async Task Images_have_a_limit_of_their_own_and_pages_none()
    {
        await using var limiter = GeneralRateLimits.Create(new RateLimitOptions { Media = 4, Api = 2 });
        var me = Guid.NewGuid();

        Assert.Equal(4, Passed(limiter, () => Get("/media/1", me), 10));
        Assert.Equal(2, Passed(limiter, () => Get("/api/v1/documents", me), 10));
        Assert.Equal(10, Passed(limiter, () => Get("/documents", me), 10));
    }

    /// <summary>
    /// Counts how many of a number of requests pass, each finished before the next.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <param name="request">Makes a request.</param>
    /// <param name="count">The requests.</param>
    /// <returns>Those that passed.</returns>
    private static int Passed(PartitionedRateLimiter<HttpContext> limiter, Func<HttpContext> request, int count)
    {
        var passed = 0;
        for (var i = 0; i < count; i++)
        {
            using var lease = limiter.AttemptAcquire(request());
            passed += lease.IsAcquired ? 1 : 0;
        }

        return passed;
    }

    /// <summary>
    /// The encryption of the token cookies with keys of its own.
    /// </summary>
    /// <returns>The cookies.</returns>
    private static TokenCookies Cookies()
        => new(new EphemeralDataProtectionProvider(), new LogThrottle(TimeProvider.System), NullLogger<TokenCookies>.Instance);

    /// <summary>
    /// The refresh cookie of a sign-in.
    /// </summary>
    /// <param name="cookies">The encryption.</param>
    /// <param name="signIn">The sign-in.</param>
    /// <param name="generation">The generation of its token.</param>
    /// <returns>The value of the cookie.</returns>
    private static string CookieOf(TokenCookies cookies, Guid signIn, int generation)
        => cookies.Protect(JwtDefaults.RefreshTokenCookie, RefreshToken.Format(RefreshToken.NewKey(), signIn, generation));

    /// <summary>
    /// A renewal of a sign-in bound to its device.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <param name="cookie">The refresh cookie, or null without one.</param>
    /// <param name="address">The client's address.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Renewal(IServiceProvider services, string? cookie, string address)
    {
        var context = Post("/api/v1/auth/session/renewal", null, address);
        context.RequestServices = services;
        if (cookie is not null)
        {
            context.Request.Headers.Cookie = $"{JwtDefaults.RefreshTokenCookie}={cookie}";
        }

        return context;
    }

    /// <summary>
    /// A request that changes something.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="person">The person, or null before the sign-in.</param>
    /// <param name="address">The client's address.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Post(string path, Guid? person, string address)
    {
        var context = Get(path, person, address: address);
        context.Request.Method = HttpMethods.Post;
        return context;
    }

    /// <summary>
    /// A request that reads.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="person">The person, or null before the sign-in.</param>
    /// <param name="metadata">What the endpoint is marked with.</param>
    /// <param name="address">The client's address.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Get(string path, Guid? person, object? metadata = null, string address = Office)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        if (person is { } id)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Subject, id.ToString())], "test"));
        }

        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(metadata is null ? [] : [metadata]), path));
        return context;
    }
}
