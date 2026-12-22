using System.Net;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The session after the sign-in: short access tokens renewed through the refresh cookie, the idle limit, the sign-out
/// and the antiforgery token.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SessionTests(OdcApplication app)
{
    [Fact]
    public async Task An_expired_access_token_is_renewed_through_the_refresh_cookie()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Deputy);

        app.Clock.Advance(TimeSpan.FromMinutes(6));

        using var response = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Demo.Deputy, (await client.RefreshContextAsync()).User?.Email);
    }

    [Fact]
    public async Task A_session_left_idle_for_over_an_hour_ends()
    {
        using var client = await app.Accounts.SignInAsync(Demo.HeadOfFinance);

        app.Clock.Advance(TimeSpan.FromMinutes(61));

        using var response = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_for_good()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Clerk);

        using var signOut = await client.PostAsync("/api/v1/auth/logout", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        // The browser forgets what it cached of the cabinet, never the cookies: those of the known device and the language stay.
        Assert.Equal("\"cache\"", Assert.Single(signOut.Headers.GetValues("Clear-Site-Data")));

        using var right = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);

        // The refresh token died with the sign-in: it cannot bring the session back later either.
        app.Clock.Advance(TimeSpan.FromMinutes(6));
        using var later = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, later.StatusCode);
        Assert.Null((await client.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task Another_device_cannot_change_anything_once_signed_out_from_elsewhere()
    {
        using var laptop = await app.Accounts.SignInAsync(Demo.Press);
        using var phone = await app.Accounts.SignInAsync(Demo.Press);

        using var signOut = await laptop.PostAsync("/api/v1/profile/sign-out-everywhere", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        // The phone's access token is still within its five minutes, but its sign-in is gone: no change goes through.
        using var change = await phone.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null);
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);

        // The device that asked keeps its sign-in, re-bound to the new security stamp.
        using var own = await laptop.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null);
        Assert.True(own.IsSuccessStatusCode, own.StatusCode.ToString());
    }

    [Fact]
    public async Task Changes_without_the_antiforgery_token_are_refused()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Director);

        using var response = await client.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null, antiforgery: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
