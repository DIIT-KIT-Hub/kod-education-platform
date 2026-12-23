using System.Net;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Services;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The rule of every cookie of the cabinet, read from the answers themselves: .NET's cookie jar takes what a browser
/// throws away, so a <c>__Host-</c> cookie of another path broke the sign-in unnoticed (review PIPE-01).
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class CookieTests(OdcApplication app)
{
    [Theory]
    [InlineData("")]
    [InlineData("/o/ORG")]
    public async Task Every_cookie_is_one_a_browser_keeps(string prefix)
    {
        app.RequireServer();
        using var client = app.CreateApiClient();
        var cookies = new List<string>();

        // The antiforgery cookie, given only to a browser without one.
        using (var context = await client.GetAsync($"{prefix}/api/v1/auth/context"))
        {
            Assert.Equal(HttpStatusCode.OK, context.StatusCode);
            cookies.AddRange(CookiesOf(context));
        }

        Assert.Contains(cookies, static cookie => cookie.Contains("odc.af=", StringComparison.Ordinal));

        // The steps before anybody is signed in: a passkey's challenge, an activation, a wrong password, signing out.
        using (var passkey = await client.PostAsync($"{prefix}/api/v1/auth/login/passkey/options", null))
        using (var activation = await client.PostAsync($"{prefix}/api/v1/auth/activation", new { Email = $"nobody-{Guid.NewGuid():N}@odc.local" }))
        using (var password = await client.PostAsync($"{prefix}/api/v1/auth/login", new LoginRequestDto($"nobody-{Guid.NewGuid():N}@odc.local", "Not-The-Password-1", RememberMe: false)))
        using (var logout = await client.PostAsync($"{prefix}/api/v1/auth/logout", null))
        using (var page = await client.GetAsync($"{prefix}/documents"))
        {
            foreach (var response in new[] { passkey, activation, password, logout, page })
            {
                Assert.True((int)response.StatusCode < 500, $"{response.RequestMessage?.RequestUri} answered {(int)response.StatusCode}");
                cookies.AddRange(CookiesOf(response));
            }
        }

        // The steps that write a cookie of their own did.
        Assert.Contains(cookies, static cookie => cookie.StartsWith(PasskeyCeremonies.CookieName + "=", StringComparison.Ordinal));
        Assert.Contains(cookies, static cookie => cookie.StartsWith(ActivationCookie.Name + "=", StringComparison.Ordinal));
        Assert.All(cookies, static cookie =>
        {
            var attributes = cookie.Split(';').Skip(1).Select(static part => part.Trim().ToLowerInvariant()).ToList();
            Assert.StartsWith("__Host-Http-odc.", cookie, StringComparison.Ordinal);
            Assert.Contains("path=/", attributes);
            Assert.Contains("secure", attributes);
            Assert.Contains("httponly", attributes);
            Assert.Contains("samesite=strict", attributes);
            Assert.DoesNotContain(attributes, static attribute => attribute.StartsWith("domain", StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// The cookies an answer sets or deletes.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <returns>The values of its <c>Set-Cookie</c> headers.</returns>
    private static IEnumerable<string> CookiesOf(HttpResponseMessage response) => response.Headers.TryGetValues("Set-Cookie", out var values) ? values : [];
}
