using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;
using Npgsql;
using ODC.Modules.Identity.Auth.Saml.Commands.CompleteSaml;
using ODC.Modules.Identity.Auth.Saml.Services;
using ODC.Modules.Identity.Auth.Sso.Commands.CompleteSso;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The way back from a provider while the cabinet itself fails: the browser opens the address, so the person must land on a
/// page of the cabinet and never on a problem document.
/// </summary>
public sealed class SsoCallbackTests
{
    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 29, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The request and the answer to it.
    /// </summary>
    private readonly DefaultHttpContext _context = new();

    [Fact]
    public async Task A_failure_of_the_cabinet_leads_back_to_the_sign_in_page()
    {
        // Review R1-E04: a busy database or a silent key showed the person {"status":503,…}.
        var (ceremonies, _) = Ceremonies();
        var ceremony = ceremonies.Begin(Guid.NewGuid(), "/documents", rememberMe: false);
        Return();
        var log = new RecordingLogger<SsoLanding>();

        // Nothing past the ceremony is asked: the database fails as the answer is used up.
        var handler = new CompleteSsoHandler(null!, ceremonies, null!, null!, null!, null!, null!, Landing(log));
        var page = await handler.HandleAsync(new CompleteSsoCommand("code", ceremony.State, null, null), TestContext.Current.CancellationToken);

        Assert.Equal("/account/login?sso=sso_unavailable", page);
        Assert.Contains(log.Messages, static m => m.Contains("was not finished", StringComparison.Ordinal));
    }

    [Fact]
    public async Task So_does_a_failure_after_the_page_of_a_saml_provider_posted_its_answer()
    {
        var (ceremonies, redemptions) = Ceremonies();
        var ceremony = ceremonies.Begin(Guid.NewGuid(), "/documents", rememberMe: false, isPosted: true);
        Return();
        var log = new RecordingLogger<SsoLanding>();

        var handler = new CompleteSamlHandler(null!, ceremonies, new SamlAssertions(_clock), redemptions, null!, Landing(log));
        var page = await handler.HandleAsync(new CompleteSamlCommand("answer", ceremony.State), TestContext.Current.CancellationToken);

        Assert.Equal("/account/login?sso=sso_unavailable", page);
        Assert.Contains(log.Messages, static m => m.Contains("was not finished", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_answer_of_one_protocol_is_not_taken_with_the_cookie_of_the_other(bool isPosted)
    {
        var (ceremonies, _) = Ceremonies();
        var ceremony = ceremonies.Begin(Guid.NewGuid(), null, rememberMe: false, isPosted);
        var cookie = Return();
        Assert.Equal(isPosted ? Microsoft.Net.Http.Headers.SameSiteMode.None : Microsoft.Net.Http.Headers.SameSiteMode.Lax, cookie.SameSite);
        Assert.True(cookie.Secure && cookie.HttpOnly);

        // Nor when the value is put under the other name.
        var other = isPosted ? SsoCeremonies.CookieName : SsoCeremonies.PostedCookieName;
        _context.Request.Headers.Cookie = $"{other}={cookie.Value}";
        var token = TestContext.Current.CancellationToken;
        Assert.Null(isPosted ? await ceremonies.TakeAsync(ceremony.State, token) : await ceremonies.TakePostedAsync(ceremony.State, token));
    }

    /// <summary>
    /// What both callbacks end with.
    /// </summary>
    /// <param name="log">The log.</param>
    /// <returns>The service, which finds no account.</returns>
    private SsoLanding Landing(RecordingLogger<SsoLanding> log) => new(null!, null!, null!, new LogThrottle(_clock), log);

    /// <summary>
    /// The ceremonies of this browser over a database that fails.
    /// </summary>
    /// <returns>The ceremonies and what uses them up.</returns>
    private (SsoCeremonies Ceremonies, TwoFactorRedemptions Redemptions) Ceremonies()
    {
        var redemptions = new TwoFactorRedemptions(new BusyDatabase(), Options.Create(new JwtOptions()), _clock);
        return (new SsoCeremonies(new HttpContextAccessor { HttpContext = _context }, new EphemeralDataProtectionProvider(), redemptions, _clock), redemptions);
    }

    /// <summary>
    /// Brings the cookie that was set back with the next request.
    /// </summary>
    /// <returns>The cookie.</returns>
    private SetCookieHeaderValue Return()
    {
        var cookie = SetCookieHeaderValue.Parse(_context.Response.Headers.SetCookie.ToString());
        _context.Request.Headers.Cookie = $"{cookie.Name}={cookie.Value}";
        return cookie;
    }

    /// <summary>
    /// A database that does not answer.
    /// </summary>
    private sealed class BusyDatabase : IServiceScopeFactory
    {
        /// <inheritdoc />
        public IServiceScope CreateScope() => throw new NpgsqlException("No connection came free in time.", new TimeoutException());
    }
}
