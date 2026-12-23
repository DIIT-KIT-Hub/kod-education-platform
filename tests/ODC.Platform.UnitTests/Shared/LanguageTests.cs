using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.UnitTests.Shared;

/// <summary>
/// The interface language of a request: the supported codes, the profile before the cookie and the cookie itself.
/// </summary>
public sealed class LanguageTests
{
    [Theory]
    [InlineData("en", "en")]
    [InlineData("EN-gb", "en")]
    [InlineData("uk_UA", "uk")]
    [InlineData(" uk ", "uk")]
    [InlineData("de", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Language_codes_are_normalized_to_the_supported_ones(string? value, string? expected)
    {
        Assert.Equal(expected, Languages.Normalize(value));
    }

    [Fact]
    public async Task The_profile_language_of_the_signed_in_user_wins_over_the_cookie()
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Language, "en")], "test")) };
        http.Request.Headers.Cookie = $"{LanguageCultureProvider.CookieName}=uk";

        var result = await new LanguageCultureProvider().DetermineProviderCultureResult(http);

        Assert.Equal("en-GB", Assert.Single(result!.UICultures).Value);
    }

    [Fact]
    public async Task Without_a_profile_language_the_cookie_decides_and_otherwise_the_default_applies()
    {
        var withCookie = new DefaultHttpContext();
        withCookie.Request.Headers.Cookie = $"{LanguageCultureProvider.CookieName}=en";
        var withJunk = new DefaultHttpContext();
        withJunk.Request.Headers.Cookie = $"{LanguageCultureProvider.CookieName}=<script>";

        Assert.Equal("en-GB", Assert.Single((await new LanguageCultureProvider().DetermineProviderCultureResult(withCookie))!.Cultures).Value);
        Assert.Null(await new LanguageCultureProvider().DetermineProviderCultureResult(withJunk));
        Assert.Null(await new LanguageCultureProvider().DetermineProviderCultureResult(new DefaultHttpContext()));
    }

    [Fact]
    public void The_language_cookie_is_a_secure_host_cookie_for_a_year()
    {
        var http = new DefaultHttpContext();

        LanguageCultureProvider.Remember(http.Response, "en");

        var cookie = http.Response.Headers.SetCookie.ToString();
        Assert.StartsWith("__Host-Http-odc.lang=en", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=31536000", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
    }
}
