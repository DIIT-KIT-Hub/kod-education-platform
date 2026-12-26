using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Queries.ListSessions;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// A sign-in in a cabinet whose authentication server is a process of its own (<c>Hosting:Role=Auth</c>): the web process
/// checks the tokens itself, has them renewed over the back channel, and signs nobody out while that server is away.
/// </summary>
/// <param name="cabinet">The cabinet.</param>
[Collection(SplitCabinetCollection.Name)]
public sealed class SeparateAuthTests(SplitCabinet cabinet)
{
    /// <summary>
    /// An address of the web process that needs a sign-in.
    /// </summary>
    private const string Documents = "/api/v1/documents";

    /// <summary>
    /// A change the web process makes for anybody signed in.
    /// </summary>
    private const string MarkRead = "/api/v1/notifications/read";

    /// <summary>
    /// Longer than an access token lives, shorter than a sign-in may be idle.
    /// </summary>
    private static readonly TimeSpan PastAccessToken = TimeSpan.FromMinutes(6);

    /// <summary>
    /// Longer than the web process trusts its last answer about a sign-in (<c>SignInStandings</c>).
    /// </summary>
    private static readonly TimeSpan PastStanding = TimeSpan.FromSeconds(6);

    /// <summary>
    /// Longer than the previous refresh token is still answered with the current one.
    /// </summary>
    private static readonly TimeSpan PastReuseInterval = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_person_signs_in_on_the_authentication_server_and_works_on_the_web_process()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Deputy);
        var renewals = cabinet.Link.Renewals;

        using var read = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        using var change = await client.PutAsync(MarkRead, null);
        Assert.True(change.IsSuccessStatusCode, change.StatusCode.ToString());

        // The web process checks a token by itself, and it has no key to make one.
        Assert.Equal(renewals, cabinet.Link.Renewals);
        Assert.NotNull(cabinet.AuthServices.GetRequiredService<JwtSigningKey>());
        Assert.Throws<InvalidOperationException>(() => cabinet.WebServices.GetRequiredService<JwtSigningKey>());
    }

    [Theory]
    [InlineData(ProcessRole.Web, "/api/v1/auth/context")]
    [InlineData(ProcessRole.Web, "/api/v1/profile")]
    [InlineData(ProcessRole.Auth, Documents)]
    [InlineData(ProcessRole.Auth, "/")]
    public async Task A_process_answers_nothing_of_the_other_and_renews_nothing_there(ProcessRole role, string path)
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Deputy);
        using var misrouted = cabinet.CreateMisroutedClient(role);
        misrouted.TakeSignInCookies((null, client.SignInCookies().Refresh));

        using var response = await misrouted.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertTouchesNoSignIn(response);
        using var working = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, working.StatusCode);
    }

    [Fact]
    public async Task The_web_process_has_an_expired_token_renewed_and_hands_the_browser_the_new_cookies()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Deputy);
        var id = await SignInIdAsync(client);
        var generation = await GenerationAsync(id);
        var before = client.SignInCookies();
        var renewals = cabinet.Link.Renewals;
        cabinet.Clock.Advance(PastAccessToken);

        using var renewed = await client.GetAsync(Documents);

        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(renewals + 1, cabinet.Link.Renewals);
        Assert.Equal(generation + 1, await GenerationAsync(id));
        var after = client.SignInCookies();
        Assert.NotNull(after.Access);
        Assert.NotNull(after.Refresh);
        Assert.NotEqual(before.Access, after.Access);
        Assert.NotEqual(before.Refresh, after.Refresh);

        // The new token is as good as one of the sign-in: nothing is renewed again, and the authentication server takes it.
        using var again = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(renewals + 1, cabinet.Link.Renewals);
        Assert.Equal(Demo.Deputy, (await client.RefreshContextAsync()).User?.Email);
        Assert.Equal(generation + 1, await GenerationAsync(id));
    }

    [Fact]
    public async Task While_the_authentication_server_is_down_nobody_is_signed_out()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Engineer);
        var id = await SignInIdAsync(client);
        var generation = await GenerationAsync(id);
        var cookies = client.SignInCookies();
        try
        {
            await cabinet.StopAuthServerAsync();

            // A token in force needs nobody.
            using var read = await client.GetAsync(Documents);
            Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            using var change = await client.PutAsync(MarkRead, null);
            Assert.True(change.IsSuccessStatusCode, change.StatusCode.ToString());

            cabinet.Clock.Advance(PastAccessToken);
            using var unavailable = await client.GetAsync(Documents);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
            Assert.Equal("sign_in_unavailable", await ApiClient.ProblemCodeAsync(unavailable));
            Assert.Equal(TimeSpan.FromSeconds(2), unavailable.Headers.RetryAfter?.Delta);
            AssertTouchesNoSignIn(unavailable);

            // What needs no sign-in is still served; the proxy tells the rest.
            using var anonymous = await client.GetAsync("/api/v1/verification/ORG-0000-0000");
            Assert.Equal(HttpStatusCode.NotFound, anonymous.StatusCode);
            Assert.Equal("verification_not_found", await ApiClient.ProblemCodeAsync(anonymous));
            AssertTouchesNoSignIn(anonymous);
            using var context = await client.GetAsync("/api/v1/auth/context");
            Assert.Equal(HttpStatusCode.BadGateway, context.StatusCode);
            Assert.Equal(cookies, client.SignInCookies());
            Assert.Equal(generation, await GenerationAsync(id));
        }
        finally
        {
            cabinet.StartAuthServer();
        }

        // The web process asks again after a pause; until then it says so, and never that the sign-in is over.
        await Eventually.UntilAsync(
            async () =>
            {
                using var response = await client.GetAsync(Documents);
                await ApiClient.ExpectAsync(response, HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable);
                return response.StatusCode == HttpStatusCode.OK;
            },
            TimeSpan.FromSeconds(20),
            "The web process renews the sign-in again");
        Assert.Equal(id, await SignInIdAsync(client));
        Assert.Equal(generation + 1, await GenerationAsync(id));
    }

    [Fact]
    public async Task A_renewal_whose_answer_was_lost_is_asked_again_and_is_no_reuse()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Deputy);
        var id = await SignInIdAsync(client);
        var generation = await GenerationAsync(id);
        var renewals = cabinet.Link.Renewals;
        cabinet.Clock.Advance(PastAccessToken);
        cabinet.Link.LoseNextAnswer();

        using var renewed = await client.GetAsync(Documents);

        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.False(cabinet.Link.LosesNextAnswer);
        Assert.Equal(renewals + 2, cabinet.Link.Renewals);

        // The first attempt rotated the token; the second got that very successor.
        Assert.Equal(generation + 1, await GenerationAsync(id));
        Assert.Empty(await AlarmsOfAsync(client.Address));

        // The browser holds the current token: its next renewal is an ordinary one.
        cabinet.Clock.Advance(PastAccessToken);
        using var next = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, next.StatusCode);
        Assert.Equal(generation + 2, await GenerationAsync(id));
        Assert.Empty(await AlarmsOfAsync(client.Address));
    }

    [Fact]
    public async Task A_reused_token_ends_the_sign_in_and_is_audited_once_with_the_browsers_address()
    {
        using var owner = await cabinet.Accounts.SignInAsync(Demo.Clerk);
        var id = await SignInIdAsync(owner);
        var stolen = owner.SignInCookies().Refresh;
        owner.ForgetAccessToken();
        using (var renewed = await owner.GetAsync(Documents))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        }

        cabinet.Clock.Advance(PastReuseInterval);
        using var thief = cabinet.CreateApiClient();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            thief.TakeSignInCookies((null, stolen));
            using var refused = await thief.GetAsync(Documents);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            Assert.True(refused.Headers.Contains(ClearSiteData.Header));
        }

        Assert.Null(await GenerationAsync(id));

        // The process that wrote the entry never saw the browser: the web process told it who asked.
        var alarm = Assert.Single(await AlarmsOfAsync(thief.Address), static e => e.Action == AuditActions.SessionRevoked);
        Assert.Equal(SplitCabinet.BrowserName, alarm.UserAgent);
        Assert.Empty(await AlarmsOfAsync(SplitCabinet.WebAddress));

        // The owner is signed out as well: nobody can tell the two apart.
        owner.ForgetAccessToken();
        using var ended = await owner.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
    }

    [Fact]
    public async Task Signing_out_on_the_authentication_server_ends_the_access_on_the_web_process()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Clerk);
        var copied = client.SignInCookies();
        using var copy = cabinet.CreateApiClient();
        copy.TakeSignInCookies(copied);
        using (var before = await copy.GetAsync(Documents))
        {
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        using var signOut = await client.PostAsync("/api/v1/auth/logout", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        // A token still within its five minutes changes nothing from this moment on.
        using var change = await copy.SendJsonAsync(HttpMethod.Put, MarkRead, null, antiforgery: false);
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);

        // It reads nothing either, once the web process asks the database again.
        cabinet.Clock.Advance(PastStanding);
        copy.TakeSignInCookies(copied);
        using var read = await copy.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);

        // Nor does the refresh token bring the sign-in back.
        copy.TakeSignInCookies(copied);
        copy.ForgetAccessToken();
        using var renewed = await copy.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, renewed.StatusCode);
        using var own = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, own.StatusCode);
    }

    [Fact]
    public async Task A_password_change_keeps_this_browser_at_work_and_ends_the_others()
    {
        // The only test of this cabinet that signs this account in: its password changes for good.
        using var laptop = await cabinet.Accounts.SignInAsync(Demo.Press);
        using var phone = await cabinet.Accounts.SignInAsync(Demo.Press);

        using var changed = await laptop.PostAsync("/api/v1/auth/password", new ChangePasswordRequestDto(cabinet.DemoPassword, "Copper-Lantern-Harbour-58"));
        await ApiClient.ExpectAsync(changed, HttpStatusCode.NoContent);

        using var refused = await phone.PutAsync(MarkRead, null);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        using var goesOn = await laptop.PutAsync(MarkRead, null);
        Assert.True(goesOn.IsSuccessStatusCode, goesOn.StatusCode.ToString());

        // The next renewal, asked by the web process, finds the sign-in bound to the new stamp.
        cabinet.Clock.Advance(PastAccessToken);
        using var renewed = await laptop.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        using var ended = await phone.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
    }

    [Fact]
    public async Task A_photo_given_to_the_web_process_is_in_the_token_of_the_next_request()
    {
        // The only test of this cabinet that signs this account in: it has no photo yet.
        using var client = cabinet.CreateApiClient();
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.HeadOfIt, cabinet.DemoPassword, RememberMe: false));
        await cabinet.Accounts.CompleteSecondFactorAsync(client, Demo.HeadOfIt, login.Next);
        Assert.Null((await client.RefreshContextAsync()).User?.PhotoId);
        using (var unfinished = await client.GetAsync(Documents))
        {
            Assert.Equal(HttpStatusCode.Forbidden, unfinished.StatusCode);
            Assert.Equal("account_setup_required", await ApiClient.ProblemCodeAsync(unfinished));
        }

        var refresh = client.SignInCookies().Refresh;
        var renewals = cabinet.Link.Renewals;
        using var form = new MultipartFormDataContent { { TestFiles.Part(TestFiles.Png(), "image/png"), "file", "photo.png" } };
        using var uploaded = await client.SendAsync(HttpMethod.Put, "/api/v1/profile/photo", form);
        await ApiClient.ExpectAsync(uploaded, HttpStatusCode.OK);
        var photo = await ApiClient.ReadAsync<Guid>(uploaded);

        // The web process cannot issue a token: it takes the outdated one back and the next request brings the new one.
        Assert.Null(client.SignInCookies().Access);
        Assert.Equal(refresh, client.SignInCookies().Refresh);
        using var ready = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal(renewals + 1, cabinet.Link.Renewals);
        var token = cabinet.WebServices.GetRequiredService<TokenCookies>().Unprotect(JwtDefaults.AccessTokenCookie, client.SignInCookies().Access);
        Assert.NotNull(token);
        Assert.Equal(photo, Guid.Parse(new JsonWebToken(token).GetClaim(AppClaimTypes.Photo).Value));
        Assert.Equal(photo, (await client.RefreshContextAsync()).User?.PhotoId);
    }

    [Fact]
    public async Task One_antiforgery_token_is_good_at_both_processes()
    {
        using var client = await cabinet.Accounts.SignInAsync(Demo.Deputy);
        var token = client.Context?.AntiforgeryToken;
        Assert.NotNull(token);

        // The authentication server gave the token out; the web process takes it, also in the request that renews the sign-in.
        using var onWeb = await client.PutAsync(MarkRead, null);
        Assert.True(onWeb.IsSuccessStatusCode, onWeb.StatusCode.ToString());
        client.ForgetAccessToken();
        using var renewing = await client.PutAsync(MarkRead, null);
        Assert.True(renewing.IsSuccessStatusCode, renewing.StatusCode.ToString());

        // And under the identity of a token the web process brought, the authentication server still takes it.
        using var onAuth = await client.PutAsync("/api/v1/auth/session/activity", new ActivityRequestDto(0));
        await ApiClient.ExpectAsync(onAuth, HttpStatusCode.OK);
        Assert.Equal(token, client.Context?.AntiforgeryToken);

        using var webWithout = await client.SendJsonAsync(HttpMethod.Put, MarkRead, null, antiforgery: false);
        Assert.Equal(HttpStatusCode.BadRequest, webWithout.StatusCode);
        using var authWithout = await client.SendJsonAsync(HttpMethod.Put, "/api/v1/auth/session/activity", new ActivityRequestDto(0), antiforgery: false);
        Assert.Equal(HttpStatusCode.BadRequest, authWithout.StatusCode);
    }

    [Fact]
    public async Task A_sign_in_bound_to_its_device_is_not_renewed_by_the_web_process_without_a_proof()
    {
        using var device = new SoftwareDevice();
        var (client, offered) = await SignInWithOfferAsync(Demo.Director);
        using var browser = client;
        var (id, challenge) = await DeviceSessions.BindAndConfirmAsync(client, device, offered);
        var generation = await GenerationAsync(id);

        // The browser of a bound sign-in renews before it sends anything, so whoever comes without a token is a stranger.
        client.ForgetAccessToken();
        using var unproven = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.Unauthorized, unproven.StatusCode);
        Assert.Equal("unauthenticated", await ApiClient.ProblemCodeAsync(unproven));
        AssertTouchesNoSignIn(unproven);

        using var request = new HttpRequestMessage(HttpMethod.Get, Documents);
        request.Headers.Add(DeviceHeaders.Skipped, "unreachable;session_identifier=\"x\"");
        using var skipped = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, skipped.StatusCode);
        Assert.Equal("session_renewal_skipped", await ApiClient.ProblemCodeAsync(skipped));
        AssertTouchesNoSignIn(skipped);
        Assert.Equal(generation, await GenerationAsync(id));

        using var renewed = await DeviceSessions.RenewAsync(client, id, device.Prove(challenge, withKey: false));
        await ApiClient.ExpectAsync(renewed, HttpStatusCode.OK);
        using var working = await client.GetAsync(Documents);
        Assert.Equal(HttpStatusCode.OK, working.StatusCode);
        Assert.Equal(generation + 1, await GenerationAsync(id));
    }

    /// <summary>
    /// Checks that an answer neither changes the sign-in cookies nor tells the browser to forget anything.
    /// </summary>
    /// <param name="response">The answer.</param>
    private static void AssertTouchesNoSignIn(HttpResponseMessage response)
    {
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.False(response.Headers.Contains(ClearSiteData.Header));
    }

    /// <summary>
    /// The identifier of a browser's sign-in, from the person's list of them.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <returns>The identifier.</returns>
    private static async Task<Guid> SignInIdAsync(ApiClient client)
        => Assert.Single(await client.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions"), static s => s.IsCurrent).Id;

    /// <summary>
    /// Signs a demo account in and reads the offer to bind the sign-in to the device.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The browser and the challenge offered.</returns>
    private async Task<(ApiClient Client, string Challenge)> SignInWithOfferAsync(string email)
    {
        // The first sign-in of an account enrols its authenticator and uploads its photo.
        using (await cabinet.Accounts.SignInAsync(email))
        {
        }

        var client = cabinet.CreateApiClient();
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, cabinet.DemoPassword, RememberMe: false));
        Assert.Equal(SignInStep.TwoFactor, login.Next);
        using var completed = await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(cabinet.Accounts.NextCode(email), RememberMe: false));
        await ApiClient.ExpectAsync(completed, HttpStatusCode.NoContent);
        var offer = Assert.Single(completed.Headers.GetValues(DeviceHeaders.Registration));
        await client.RefreshContextAsync();
        return (client, offer.Split('"')[^2]);
    }

    /// <summary>
    /// Reads how often the token of a sign-in was rotated.
    /// </summary>
    /// <param name="id">The sign-in.</param>
    /// <returns>The generation, or <see langword="null"/> when it ended.</returns>
    private Task<int?> GenerationAsync(Guid id)
        => cabinet.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().RefreshTokenFamilies
            .Where(f => f.Id == id)
            .Select(static f => (int?)f.Generation)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken));

    /// <summary>
    /// Reads what the platform's trail holds about reused or suspicious tokens from an address (every browser of the tests
    /// has one of its own).
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The entries.</returns>
    private Task<List<AuditEntry>> AlarmsOfAsync(string address)
        => cabinet.InScopeAsync(services => services.GetRequiredService<MasterDbContext>().AuditEntries
            .AsNoTracking()
            .Where(e => e.IpAddress == address && (e.Action == AuditActions.SessionRevoked || e.Action == AuditActions.SessionAnomaly))
            .ToListAsync(TestContext.Current.CancellationToken));
}
