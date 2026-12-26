using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// The encrypted token cookies: what is written is read back in its own cookie alone, anything else counts as no cookie,
/// and the largest one still fits what a browser keeps.
/// </summary>
public sealed class TokenCookiesTests : IDisposable
{
    /// <summary>
    /// The most a browser keeps of one cookie (RFC 6265 §6.1), its name and attributes included.
    /// </summary>
    private const int BrowserLimit = 4096;

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The folder of the signing key and of the Data Protection keys.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The cookies under test.
    /// </summary>
    private readonly TokenCookies _cookies;

    /// <summary>
    /// Initializes a new instance of the <see cref="TokenCookiesTests"/> class with the encryption production uses.
    /// </summary>
    public TokenCookiesTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.Configure<IdentityOptions>(static options => options.ClaimsIdentity.UserIdClaimType = AppClaimTypes.Subject);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<IHostEnvironment>(_folder.Environment);
        services.AddSingleton(DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(_folder.Path, "data-protection"))));
        services.AddSingleton<LogThrottle>();
        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton(static p => new JwtVerificationKeys(p.GetRequiredService<JwtSigningKey>()));
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<TokenCookies>();
        _services = services.BuildServiceProvider();
        _cookies = _services.GetRequiredService<TokenCookies>();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _services.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void The_largest_access_token_fits_a_cookie()
    {
        var now = _clock.GetUtcNow();
        var issued = _services.GetRequiredService<JwtTokenService>().IssueAccessToken(
            [
                new Claim(AppClaimTypes.Subject, Guid.CreateVersion7().ToString()),
                new Claim(AppClaimTypes.Language, "uk"),
                new Claim(AppClaimTypes.Photo, Guid.CreateVersion7().ToString()),
                .. Permissions.All.Select(static p => new Claim(AppClaimTypes.Permission, p.Code)),
            ],
            new SignInContext(Guid.CreateVersion7(), now, "mfa", IsPersistent: true),
            now.AddHours(12),
            now);

        var context = new DefaultHttpContext();
        context.Response.Cookies.Append(
            JwtDefaults.AccessTokenCookie,
            _cookies.Protect(JwtDefaults.AccessTokenCookie, issued.Token),
            new CookieOptions { HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", Expires = issued.ExpiresAt });

        var written = Assert.Single(context.Response.Headers.SetCookie)!;
        Assert.InRange(Encoding.UTF8.GetByteCount(written), 1, BrowserLimit);
    }

    [Theory]
    [InlineData(JwtDefaults.AccessTokenCookie)]
    [InlineData(JwtDefaults.RefreshTokenCookie)]
    [InlineData(JwtDefaults.TwoFactorCookie)]
    public void A_value_is_read_in_its_own_cookie_alone(string cookie)
    {
        const string token = "header.payload.signature";
        var value = _cookies.Protect(cookie, token);

        Assert.DoesNotContain("payload", value, StringComparison.Ordinal);
        foreach (var other in new[] { JwtDefaults.AccessTokenCookie, JwtDefaults.RefreshTokenCookie, JwtDefaults.TwoFactorCookie })
        {
            Assert.Equal(other == cookie ? token : null, _cookies.Unprotect(other, value));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("header.payload.signature")]
    [InlineData("not base64 at all!")]
    [InlineData("CfDJ8AAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void What_the_cabinet_did_not_write_counts_as_no_cookie(string? value)
        => Assert.Null(_cookies.Unprotect(JwtDefaults.AccessTokenCookie, value));
}
