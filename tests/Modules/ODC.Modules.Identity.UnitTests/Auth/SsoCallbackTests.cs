using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;
using Npgsql;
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

    [Fact]
    public async Task A_failure_of_the_cabinet_leads_back_to_the_sign_in_page()
    {
        // Review R1-E04: a busy database or a silent key showed the person {"status":503,…}.
        var context = new DefaultHttpContext();
        var redemptions = new TwoFactorRedemptions(new BusyDatabase(), Options.Create(new JwtOptions()), _clock);
        var ceremonies = new SsoCeremonies(new HttpContextAccessor { HttpContext = context }, new EphemeralDataProtectionProvider(), redemptions, _clock);
        var ceremony = ceremonies.Begin(Guid.NewGuid(), "/documents", rememberMe: false);
        var cookie = SetCookieHeaderValue.Parse(context.Response.Headers.SetCookie.ToString());
        context.Request.Headers.Cookie = $"{cookie.Name}={cookie.Value}";
        var log = new RecordingLogger<CompleteSsoHandler>();

        // Nothing past the ceremony is asked: the database fails as the answer is used up.
        var handler = new CompleteSsoHandler(null!, ceremonies, null!, null!, null!, null!, null!, null!, null!, null!, new LogThrottle(_clock), log);
        var page = await handler.HandleAsync(new CompleteSsoCommand("code", ceremony.State, null, null), TestContext.Current.CancellationToken);

        Assert.Equal("/account/login?sso=sso_unavailable", page);
        Assert.Contains(log.Messages, static m => m.Contains("was not finished", StringComparison.Ordinal));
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
