using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Queries.ListSessions;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// A sign-in bound to the device of its browser (W3C Device Bound Session Credentials), driven the way Chrome does it: the
/// offer of a completed sign-in, the registration of the key, the renewals signed with it — and what copied cookies are
/// worth without it.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DeviceBindingTests(OdcApplication app)
{
    /// <summary>
    /// The address the cookies belong to.
    /// </summary>
    private static readonly Uri Site = new("https://localhost");

    [Fact]
    public async Task A_browser_with_a_key_renews_with_it_and_its_copied_cookies_renew_nothing()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (id, challenge) = await BindAsync(client, device, offered);
        Assert.False(await IsShownBoundAsync(client));

        // The first proof confirms the binding; the answer brings the challenge of the next one.
        ForgetAccessToken(client);
        var before = await GenerationAsync(id);
        using (var renewed = await RenewAsync(client, id, device.Prove(challenge, withKey: false)))
        {
            await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
            Assert.Empty(await renewed.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
            Assert.Equal(before + 1, await GenerationAsync(id));
            challenge = ChallengeOf(renewed, id);
        }

        Assert.True(await IsShownBoundAsync(client));

        // Whoever holds the refresh cookie alone gets a stranger's answer, and the sign-in goes on.
        ForgetAccessToken(client);
        using (var stolen = await client.GetAsync("/api/v1/documents"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, stolen.StatusCode);
            Assert.Equal("unauthenticated", await ApiClient.ProblemCodeAsync(stolen));
            Assert.False(stolen.Headers.Contains(ClearSiteData.Header));
            Assert.False(stolen.Headers.Contains("Set-Cookie"));
        }

        Assert.Equal(before + 1, await GenerationAsync(id));
        using (var again = await RenewAsync(client, id, device.Prove(challenge, withKey: false)))
        {
            await ApiClient.ExpectAsync(again, HttpStatusCode.OK);
        }

        using var working = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, working.StatusCode);
    }

    [Fact]
    public async Task A_browser_that_could_not_renew_is_asked_to_try_again_and_stays_signed_in()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        await ConfirmAsync(client, device, offered);
        ForgetAccessToken(client);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/auth/context");
        request.Headers.Add(DeviceHeaders.Skipped, "unreachable;session_identifier=\"x\"");
        using var skipped = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, skipped.StatusCode);
        Assert.Equal("session_renewal_skipped", await ApiClient.ProblemCodeAsync(skipped));
        Assert.NotNull(skipped.Headers.RetryAfter);
        Assert.False(skipped.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_proof_of_another_key_renews_nothing_and_ends_nothing()
    {
        using var device = new SoftwareDevice();
        using var other = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (id, challenge) = await ConfirmAsync(client, device, offered);
        var before = await GenerationAsync(id);
        var audited = await RefusedProofsAsync();

        foreach (var proof in new[] { other.Prove(challenge, withKey: false), device.Prove(challenge, withKey: true), "made.up.proof" })
        {
            using var refused = await RenewAsync(client, id, proof);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("device_binding_invalid", await ApiClient.ProblemCodeAsync(refused));
            Assert.False(refused.Headers.Contains("Set-Cookie"));
        }

        Assert.Equal(before, await GenerationAsync(id));
        Assert.Equal(3, await RefusedProofsAsync() - audited);
        using var renewed = await RenewAsync(client, id, device.Prove(challenge, withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refused_proofs_of_one_sign_in_are_read_and_audited_only_a_few_times_a_minute()
    {
        using var device = new SoftwareDevice();
        using var other = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (id, challenge) = await ConfirmAsync(client, device, offered);
        var before = await GenerationAsync(id);
        var audited = await RefusedProofsAsync();

        // Whoever holds only the cookie may send as many wrong proofs as the address's limit lets through.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var refused = await RenewAsync(client, id, other.Prove(challenge, withKey: false));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        foreach (var proof in new[] { other.Prove(challenge, withKey: false), device.Prove(challenge, withKey: false) })
        {
            using var paused = await RenewAsync(client, id, proof);
            Assert.Equal(HttpStatusCode.TooManyRequests, paused.StatusCode);
            Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(paused));
            Assert.NotNull(paused.Headers.RetryAfter);
            Assert.False(paused.Headers.Contains("Set-Cookie"));
        }

        // Nothing was renewed or ended, and the trail holds the five that were read, not the rest.
        Assert.Equal(before, await GenerationAsync(id));
        Assert.Equal(5, await RefusedProofsAsync() - audited);
    }

    [Fact]
    public async Task A_proof_works_once_and_an_old_challenge_is_answered_with_a_new_one()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (id, challenge) = await ConfirmAsync(client, device, offered);
        var proof = device.Prove(challenge, withKey: false);
        using (var first = await RenewAsync(client, id, proof))
        {
            await ApiClient.ExpectAsync(first, HttpStatusCode.OK);
        }

        var before = await GenerationAsync(id);
        foreach (var refused in new[] { proof, null, device.Prove(offered, withKey: false) })
        {
            using var asked = await RenewAsync(client, id, refused);
            Assert.Equal(HttpStatusCode.Forbidden, asked.StatusCode);
            Assert.False(asked.Headers.Contains("Set-Cookie"));
            challenge = ChallengeOf(asked, id);
        }

        Assert.Equal(before, await GenerationAsync(id));

        // The browser kept the challenge too long: another round trip, no more.
        app.Clock.Advance(TimeSpan.FromMinutes(11));
        using var late = await RenewAsync(client, id, device.Prove(challenge, withKey: false));
        Assert.Equal(HttpStatusCode.Forbidden, late.StatusCode);
        using var renewed = await RenewAsync(client, id, device.Prove(ChallengeOf(late, id), withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_sign_in_is_bound_once_by_a_proof_made_for_it()
    {
        using var device = new SoftwareDevice();
        using var thief = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (other, foreign) = await SignInAsync(Demo.Deputy);
        using var elsewhere = other;

        foreach (var proof in new[] { null, "made.up.proof", device.Prove(foreign, withKey: true), device.Prove(offered, withKey: false) })
        {
            using var refused = await RegisterAsync(client, proof);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("device_binding_invalid", await ApiClient.ProblemCodeAsync(refused));
        }

        var (id, challenge) = await BindAsync(client, device, offered);
        using var replaced = await RegisterAsync(client, thief.Prove(offered, withKey: true));
        Assert.Equal(HttpStatusCode.BadRequest, replaced.StatusCode);
        using var renewed = await RenewAsync(client, id, device.Prove(challenge, withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);

        // Nobody binds without a sign-in.
        using var stranger = app.CreateApiClient();
        using var anonymous = await RegisterAsync(stranger, device.Prove(offered, withKey: true));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_sign_in_whose_key_renewed_nothing_yet_is_renewed_by_its_cookie(bool bound)
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        if (bound)
        {
            await BindAsync(client, device, offered);
        }

        ForgetAccessToken(client);
        using var response = await client.GetAsync("/api/v1/documents");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Set-Cookie"));
        Assert.False(response.Headers.Contains(DeviceHeaders.Registration));
    }

    [Fact]
    public async Task A_renewal_without_its_session_or_after_signing_out_is_a_strangers()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var (id, challenge) = await ConfirmAsync(client, device, offered);
        var proof = device.Prove(challenge, withKey: false);
        foreach (var named in new Guid?[] { null, Guid.CreateVersion7() })
        {
            using var refused = await RenewAsync(client, named, proof);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.Equal("unauthenticated", await ApiClient.ProblemCodeAsync(refused));
            Assert.Equal(BearerChallenge.Plain, Assert.Single(refused.Headers.WwwAuthenticate).ToString());
            Assert.False(refused.Headers.Contains("Set-Cookie"));
        }

        await client.RefreshContextAsync();
        using var signOut = await client.PostAsync("/api/v1/auth/logout", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);
        using var late = await RenewAsync(client, id, proof);
        Assert.Equal(HttpStatusCode.Unauthorized, late.StatusCode);
    }

    [Fact]
    public async Task An_older_refresh_token_ends_the_sign_in_at_the_renewal_too()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInAsync(Demo.Deputy);
        using var browser = client;
        var old = RefreshCookie(client).Value;
        var (id, challenge) = await ConfirmAsync(client, device, offered);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        RefreshCookie(client).Value = old;

        using var reused = await RenewAsync(client, id, device.Prove(challenge, withKey: false));

        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
        Assert.True(reused.Headers.Contains(ClearSiteData.Header));
        Assert.Equal(BearerChallenge.InvalidToken, Assert.Single(reused.Headers.WwwAuthenticate).ToString());
        Assert.Null(await GenerationAsync(id));
    }

    /// <summary>
    /// The refresh cookie of a browser.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <returns>The cookie in its jar.</returns>
    private static Cookie RefreshCookie(ApiClient client) => client.Cookies.GetCookies(Site)[JwtDefaults.RefreshTokenCookie]!;

    /// <summary>
    /// Removes the access cookie from a browser, as when its life is over.
    /// </summary>
    /// <param name="client">The browser.</param>
    private static void ForgetAccessToken(ApiClient client)
    {
        if (client.Cookies.GetCookies(Site)[JwtDefaults.AccessTokenCookie] is { } cookie)
        {
            cookie.Expired = true;
        }
    }

    /// <summary>
    /// Whether the list of the person's sign-ins says that this one is bound to its device.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <returns>The result.</returns>
    private static async Task<bool> IsShownBoundAsync(ApiClient client)
        => Assert.Single(await client.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions"), static s => s.IsCurrent).IsDeviceBound;

    /// <summary>
    /// Sends the proof of a new key, as the browser does after a sign-in that offered the binding.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="proof">The proof, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> RegisterAsync(ApiClient client, string? proof)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, DeviceHeaders.RegistrationPath);
        if (proof is not null)
        {
            request.Headers.Add(DeviceHeaders.Response, $"\"{proof}\"");
        }

        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Renews a sign-in, as the browser does when the access cookie is over.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="id">The session it names, or <see langword="null"/> for none.</param>
    /// <param name="proof">The proof, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> RenewAsync(ApiClient client, Guid? id, string? proof)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, DeviceHeaders.RefreshPath);
        if (id is { } session)
        {
            request.Headers.Add(DeviceHeaders.SessionId, $"\"{session:D}\"");
        }

        if (proof is not null)
        {
            request.Headers.Add(DeviceHeaders.Response, $"\"{proof}\"");
        }

        return await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads the challenge an answer brings for the next renewal.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="id">The session it must be for.</param>
    /// <returns>The challenge.</returns>
    private static string ChallengeOf(HttpResponseMessage response, Guid id)
    {
        var parts = Assert.Single(response.Headers.GetValues(DeviceHeaders.Challenge)).Split(';');
        Assert.Equal($"id=\"{id:D}\"", parts[1]);
        return parts[0].Trim('"');
    }

    /// <summary>
    /// Binds a sign-in to a device and checks the session instructions.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="device">Its device.</param>
    /// <param name="offered">The challenge of the offer.</param>
    /// <returns>The sign-in and the challenge of its first renewal.</returns>
    private static async Task<(Guid Id, string Challenge)> BindAsync(ApiClient client, SoftwareDevice device, string offered)
    {
        using var response = await RegisterAsync(client, device.Prove(offered, withKey: true));
        await ApiClient.ExpectAsync(response, HttpStatusCode.OK);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var instructions = body.RootElement;
        var id = instructions.GetProperty("session_identifier").GetGuid();
        Assert.Equal(DeviceHeaders.RefreshPath, instructions.GetProperty("refresh_url").GetString());
        Assert.Equal("https://localhost", instructions.GetProperty("scope").GetProperty("origin").GetString());
        Assert.False(instructions.GetProperty("scope").GetProperty("include_site").GetBoolean());
        var cookie = Assert.Single(instructions.GetProperty("credentials").EnumerateArray());
        Assert.Equal(JwtDefaults.AccessTokenCookie, cookie.GetProperty("name").GetString());

        // The access cookie comes again, and goes before its token does.
        var access = Assert.Single(response.Headers.GetValues("Set-Cookie"), static c => c.StartsWith(JwtDefaults.AccessTokenCookie + "=", StringComparison.Ordinal));
        var life = access.Split(';').Select(static part => part.Trim()).Single(static part => part.StartsWith("max-age=", StringComparison.OrdinalIgnoreCase));
        Assert.InRange(int.Parse(life["max-age=".Length..], System.Globalization.CultureInfo.InvariantCulture), 240, 270);
        return (id, ChallengeOf(response, id));
    }

    /// <summary>
    /// Binds a sign-in and renews it once with the key: from then on nothing else renews it.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="device">Its device.</param>
    /// <param name="offered">The challenge of the offer.</param>
    /// <returns>The sign-in and the challenge of its next renewal.</returns>
    private static async Task<(Guid Id, string Challenge)> ConfirmAsync(ApiClient client, SoftwareDevice device, string offered)
    {
        var (id, challenge) = await BindAsync(client, device, offered);
        using var renewed = await RenewAsync(client, id, device.Prove(challenge, withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
        return (id, ChallengeOf(renewed, id));
    }

    /// <summary>
    /// Signs a demo account in with its password and a code and reads the offer of the binding.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The browser and the challenge offered.</returns>
    private async Task<(ApiClient Client, string Challenge)> SignInAsync(string email)
    {
        // The first sign-in of an account enrols its authenticator and uploads its photo.
        using (await app.Accounts.SignInAsync(email))
        {
        }

        var client = app.CreateApiClient();
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, app.DemoPassword, RememberMe: false));
        Assert.Equal(SignInStep.TwoFactor, login.Next);
        using var completed = await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.NextCode(email), RememberMe: false));
        await ApiClient.ExpectAsync(completed, HttpStatusCode.NoContent);
        var offer = Assert.Single(completed.Headers.GetValues(DeviceHeaders.Registration));
        Assert.StartsWith($"(ES256 RS256);path=\"{DeviceHeaders.RegistrationPath}\";challenge=\"", offer, StringComparison.Ordinal);
        await client.RefreshContextAsync();
        return (client, offer.Split('"')[^2]);
    }

    /// <summary>
    /// Counts the refused proofs of renewals the platform's trail holds: the tests share one cabinet, so each looks at what
    /// it added.
    /// </summary>
    /// <returns>The number of entries.</returns>
    private Task<int> RefusedProofsAsync()
        => app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries
            .CountAsync(static e => e.Action == AuditActions.SessionAnomaly && EF.Functions.Like(e.Details!, "Продовження входу з доказом%"), TestContext.Current.CancellationToken));

    /// <summary>
    /// Reads how often the token of a sign-in was rotated.
    /// </summary>
    /// <param name="id">The sign-in.</param>
    /// <returns>The generation, or <see langword="null"/> when it ended.</returns>
    private Task<int?> GenerationAsync(Guid id)
        => app.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().RefreshTokenFamilies
            .Where(f => f.Id == id)
            .Select(static f => (int?)f.Generation)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken));
}
