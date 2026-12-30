using System.Net;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Queries.ListSessions;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Dtos;
using ODC.Web.Realtime;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The session after the sign-in: short access tokens renewed through the refresh cookie, the idle limit, the sign-out
/// and the antiforgery token.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SessionTests(OdcApplication app)
{
    /// <summary>
    /// The address the cookies belong to.
    /// </summary>
    private static readonly Uri Site = new("https://localhost");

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

        // The browser learns that its sign-in is over and forgets what it kept; its next 401 is a stranger's.
        using var response = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(ClearSiteData.Value, Assert.Single(response.Headers.GetValues(ClearSiteData.Header)));
        Assert.Equal(BearerChallenge.InvalidToken, Assert.Single(response.Headers.WwwAuthenticate).ToString());
        using var stranger = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, stranger.StatusCode);
        Assert.False(stranger.Headers.Contains(ClearSiteData.Header));

        // Every 401 names its challenge (RFC 9110 §15.5.2); invalid_token only where a sign-in was presented.
        Assert.Equal(BearerChallenge.Plain, Assert.Single(stranger.Headers.WwwAuthenticate).ToString());
    }

    [Fact]
    public async Task An_address_nothing_answers_at_renews_no_sign_in()
    {
        // Review PIPE-03: GET /x.png with the refresh cookie alone rotated it.
        using var client = await app.Accounts.SignInAsync(Demo.Deputy);
        ForgetAccessToken(client);
        var before = await GenerationsAsync();

        using var response = await client.GetAsync("/x.png");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(before, await GenerationsAsync());
        using var signedIn = await client.GetAsync("/api/v1/auth/session");
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    [Fact]
    public async Task A_sign_in_that_renews_its_tokens_too_often_is_put_off_and_still_stands()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Deputy);
        for (var i = 0; i < RenewalLimiter.MaxRotations; i++)
        {
            ForgetAccessToken(client);
            using var renewed = await client.GetAsync("/api/v1/auth/session");
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        }

        // An address that needs no sign-in is refused too: its answer would tell the client that nobody is signed in.
        ForgetAccessToken(client);
        foreach (var address in new[] { "/api/v1/auth/session", "/api/v1/auth/context" })
        {
            using var refused = await client.GetAsync(address);
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(refused));
            Assert.InRange(refused.Headers.RetryAfter?.Delta ?? TimeSpan.Zero, TimeSpan.FromSeconds(1), RenewalLimiter.Period);
            Assert.False(refused.Headers.Contains("Set-Cookie"));
            Assert.False(refused.Headers.Contains(ClearSiteData.Header));
        }

        app.Clock.Advance(RenewalLimiter.Period);
        using var later = await client.GetAsync("/api/v1/auth/session");
        Assert.Equal(HttpStatusCode.OK, later.StatusCode);
    }

    [Fact]
    public async Task What_an_open_page_sends_by_itself_does_not_keep_an_idle_session()
    {
        // JWT-03: the live connection came back every five minutes and moved the idle limit with each renewal.
        using var client = await app.Accounts.SignInAsync(Demo.HeadOfIt);
        for (var i = 0; i < 11; i++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(5));
            using var negotiated = await client.SendAsync(HttpMethod.Post, $"{LiveHub.Route}/negotiate?negotiateVersion=1");
            Assert.Equal(HttpStatusCode.OK, negotiated.StatusCode);
        }

        // Asking how much is left prolongs nothing either.
        var left = await client.GetAsync<SessionDto>("/api/v1/auth/session");
        Assert.True(left is { CanExtend: true, SecondsLeft: > 0 and <= 300 }, left.ToString());

        app.Clock.Advance(TimeSpan.FromMinutes(6));
        using var response = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var late = await client.PutAsync("/api/v1/auth/session/activity", new ActivityRequestDto(0));
        Assert.Equal(HttpStatusCode.Unauthorized, late.StatusCode);
    }

    [Fact]
    public async Task A_person_at_work_stays_signed_in_until_twelve_hours_after_the_sign_in()
    {
        using var client = await app.Accounts.SignInAsync(Demo.HeadOfIt);
        var canExtend = new List<bool>();
        for (var i = 0; i < 23; i++)
        {
            app.Clock.Advance(TimeSpan.FromMinutes(30));
            using var reported = await client.PutAsync("/api/v1/auth/session/activity", new ActivityRequestDto(30));
            await ApiClient.ExpectAsync(reported, HttpStatusCode.OK);
            canExtend.Add((await ApiClient.ReadAsync<SessionDto>(reported)).CanExtend);
        }

        // Half an hour is left: activity no longer moves the end.
        Assert.True(canExtend[0]);
        Assert.False(canExtend[^1]);

        using var working = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, working.StatusCode);
        app.Clock.Advance(TimeSpan.FromMinutes(31));
        using var over = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, over.StatusCode);
    }

    [Fact]
    public async Task A_moment_of_activity_must_be_a_past_one()
    {
        using var client = await app.Accounts.SignInAsync(Demo.HeadOfIt);

        using var future = await client.PutAsync("/api/v1/auth/session/activity", new ActivityRequestDto(-60));

        Assert.Equal(HttpStatusCode.BadRequest, future.StatusCode);

        // Review SF-7: a body that names no moment counted as an activity of this very second.
        using var missing = await client.PutAsync("/api/v1/auth/session/activity", new { });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("validation", await ApiClient.ProblemCodeAsync(missing));
    }

    [Fact]
    public async Task Signing_out_ends_the_session_for_good()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Clerk);

        using var signOut = await client.PostAsync("/api/v1/auth/logout", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        // The browser forgets what it cached and stored of the cabinet, never the cookies: those of the known device and the
        // language stay.
        Assert.Equal("\"cache\", \"storage\"", Assert.Single(signOut.Headers.GetValues("Clear-Site-Data")));

        using var right = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, right.StatusCode);
        Assert.False(right.Headers.Contains(ClearSiteData.Header));

        // The refresh token died with the sign-in: it cannot bring the session back later either.
        app.Clock.Advance(TimeSpan.FromMinutes(6));
        using var later = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, later.StatusCode);
        Assert.Null((await client.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task Another_device_cannot_change_anything_once_signed_out_from_elsewhere()
    {
        EndTheOnesOfOtherTests();
        using var laptop = await app.Accounts.SignInAsync(Demo.Press);
        using var phone = await app.Accounts.SignInAsync(Demo.Press);

        using var signOut = await laptop.PostAsync("/api/v1/profile/sign-out-everywhere", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        // The phone's access token is still within its five minutes, but its sign-in is gone: no change goes through.
        using var change = await phone.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null);
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);
        Assert.True(change.Headers.Contains(ClearSiteData.Header));

        // Nor does it read anything more.
        using var read = await phone.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);

        // The device that asked keeps its sign-in, re-bound to the new security stamp.
        using var own = await laptop.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null);
        Assert.True(own.IsSuccessStatusCode, own.StatusCode.ToString());
    }

    [Fact]
    public async Task A_new_device_ends_no_sign_in_of_an_earlier_one_until_a_day_has_passed()
    {
        // A password and a code taken from the owner must not put the owner out.
        EndTheOnesOfOtherTests();
        using var owner = await app.Accounts.SignInAsync(Demo.Press);
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        using var stranger = await app.Accounts.SignInAsync(Demo.Press);
        var listed = await stranger.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions");
        var protectedOne = Assert.Single(listed, static s => !s.IsCurrent);
        Assert.False(protectedOne.CanEnd);
        Assert.NotNull(Assert.Single(listed, static s => s.IsCurrent).FreshUntil);

        using var one = await stranger.DeleteAsync($"/api/v1/profile/sessions/{protectedOne.Id}");
        using var all = await stranger.PostAsync("/api/v1/profile/sign-out-everywhere", null);
        Assert.Equal([(HttpStatusCode.Forbidden, "fresh_sign_in"), (HttpStatusCode.Forbidden, "fresh_sign_in")], new[]
        {
            (one.StatusCode, await ApiClient.ProblemCodeAsync(one)),
            (all.StatusCode, await ApiClient.ProblemCodeAsync(all)),
        });

        // The owner's own device ends it at once.
        using var ended = await owner.PostAsync("/api/v1/profile/sign-out-everywhere", null);
        await ApiClient.ExpectAsync(ended, HttpStatusCode.NoContent, HttpStatusCode.OK);
    }

    [Fact]
    public async Task One_of_the_other_sign_ins_is_ended_from_the_list_with_its_live_connection()
    {
        // Reviews JWT-N1 (OWASP ASVS 5.0 §7.5.2) and PIPE-04.
        EndTheOnesOfOtherTests();
        using var laptop = await app.Accounts.SignInAsync(Demo.Press);
        using var phone = await app.Accounts.SignInAsync(Demo.Press);
        using var stranger = await app.Accounts.SignInAsync(Demo.Clerk);
        var phoneId = Assert.Single(await phone.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions"), static s => s.IsCurrent).Id;
        var strangerId = Assert.Single(await stranger.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions"), static s => s.IsCurrent).Id;
        var mine = await laptop.GetAsync<List<ActiveSessionDto>>("/api/v1/profile/sessions");
        var own = Assert.Single(mine, static s => s.IsCurrent).Id;
        Assert.Contains(mine, s => s.Id == phoneId && !s.IsCurrent);
        Assert.DoesNotContain(mine, s => s.Id == strangerId);
        await using var live = app.LiveConnection(phone);
        var closed = Closed(live);
        await live.StartAsync(TestContext.Current.CancellationToken);

        using var foreign = await laptop.DeleteAsync($"/api/v1/profile/sessions/{strangerId}");
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var current = await laptop.DeleteAsync($"/api/v1/profile/sessions/{own}");
        Assert.Equal("current_session", await ApiClient.ProblemCodeAsync(current));
        using var ended = await laptop.DeleteAsync($"/api/v1/profile/sessions/{phoneId}");
        await ApiClient.ExpectAsync(ended, HttpStatusCode.NoContent);

        await closed.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        using var read = await phone.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        using var goesOn = await laptop.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, goesOn.StatusCode);
    }

    [Fact]
    public async Task Signing_out_elsewhere_closes_the_live_connections_of_the_other_devices_only()
    {
        // Review PIPE-04: an open connection went on receiving for up to five minutes.
        EndTheOnesOfOtherTests();
        using var laptop = await app.Accounts.SignInAsync(Demo.Press);
        using var phone = await app.Accounts.SignInAsync(Demo.Press);
        await using var own = app.LiveConnection(laptop);
        await using var other = app.LiveConnection(phone);
        var closed = Closed(other);
        await own.StartAsync(TestContext.Current.CancellationToken);
        await other.StartAsync(TestContext.Current.CancellationToken);

        using var signOut = await laptop.PostAsync("/api/v1/profile/sign-out-everywhere", null);
        await ApiClient.ExpectAsync(signOut, HttpStatusCode.NoContent, HttpStatusCode.OK);

        await closed.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.Equal(HubConnectionState.Connected, own.State);
    }

    [Fact]
    public async Task Changes_without_the_antiforgery_token_are_refused()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Director);

        using var response = await client.SendJsonAsync(HttpMethod.Put, "/api/v1/notifications/read", null, antiforgery: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("cross-site", false)]
    [InlineData("same-site", false)]
    [InlineData("same-origin", true)]
    [InlineData("none", true)]
    public async Task Changes_a_browser_marks_as_another_sites_are_refused_even_with_the_token(string site, bool accepted)
    {
        using var client = await app.Accounts.SignInAsync(Demo.Director);
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/auth/session/activity") { Content = JsonContent.Create(new ActivityRequestDto(0)) };
        request.Headers.Add("X-CSRF-TOKEN", (await client.RefreshContextAsync()).AntiforgeryToken);
        request.Headers.Add("Sec-Fetch-Site", site);

        using var response = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("https://elsewhere.example", false)]
    [InlineData("null", false)]
    [InlineData("https://localhost", true)]
    public async Task The_live_hub_is_closed_to_pages_of_other_sites_before_it_connects(string origin, bool accepted)
    {
        using var client = await app.Accounts.SignInAsync(Demo.Director);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{LiveHub.Route}/negotiate?negotiateVersion=1");
        request.Headers.Add("Origin", origin);

        using var response = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(accepted ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_demoted_administrator_changes_nothing_more_with_the_token_of_before()
    {
        const string email = "former.admin@odc.local";
        using var admin = await app.Accounts.AdminAsync();
        var id = await UserAdministration.CreateUserAsync(admin, email, "FUND-PROJ", SystemRoles.Administrator, "FUND");

        // The invitation first: the next e-mail is the one with the code.
        await app.Mailbox.WaitForAsync(email);
        using var former = await app.Accounts.ActivateAsync(email, "Former-Admin-Pass-42");
        var units = await former.GetAsync<List<UnitOptionDto>>("/o/FUND/api/v1/users/units");
        var employee = (await former.GetAsync<List<RoleOptionDto>>("/o/FUND/api/v1/users/roles")).Single(static r => r.Code == SystemRoles.Employee);
        PositionInputDto[] positions = [new(units.Single(static u => u.Code == "FUND-PROJ").Id, employee.Id, null, IsPrimary: true)];

        // The position changed behind the cabinet's back: the sign-in goes on, its token still says "administrator", and the
        // database is asked before a change.
        await app.InScopeAsync(async services =>
        {
            var fund = (await services.GetRequiredService<OrganizationRegistry>().FindByCodeAsync("FUND", TestContext.Current.CancellationToken))!;
            await services.GetRequiredService<OrganizationScopes>().RunAsync(
                fund,
                inside => inside.GetRequiredService<OrganizationDbContext>().StaffPositions.Where(p => p.UserId == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(static p => p.RoleId, employee.Id), TestContext.Current.CancellationToken));
            return true;
        });
        using var forbidden = await former.PostAsync("/o/ORG/api/v1/users", new UserFormDto("nobody@odc.local", "Ніхто", "Ніхто", null, null, positions, [], []));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        // The way the cabinet does it: the sign-ins end, reads included.
        await SaveAsync(SystemRoles.Administrator);
        using var again = await app.Accounts.SignInAsync(email, "Former-Admin-Pass-42");
        using var before = await again.GetAsync("/o/ORG/api/v1/users");
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        await SaveAsync(SystemRoles.Employee);
        using var change = await again.PostAsync("/o/ORG/api/v1/users", new UserFormDto("nobody@odc.local", "Ніхто", "Ніхто", null, null, positions, [], []));
        Assert.Equal(HttpStatusCode.Unauthorized, change.StatusCode);
        using var read = await again.GetAsync("/o/ORG/api/v1/users");
        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);

        async Task SaveAsync(string role)
        {
            var roles = await admin.GetAsync<List<RoleOptionDto>>("/o/FUND/api/v1/users/roles");
            using var saved = await UserAdministration.UpdateUserAsync(
                admin,
                id,
                new UserFormDto(email, "Тестовий", "Користувач", null, null, [positions[0] with { RoleId = roles.Single(r => r.Code == role).Id }], [], []),
                "FUND");
            await ApiClient.ExpectAsync(saved, HttpStatusCode.OK, HttpStatusCode.NoContent);
        }
    }

    /// <summary>
    /// Removes the access token from a browser, as when it has expired: the next request renews it.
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
    /// Waits for a live connection to close.
    /// </summary>
    /// <param name="connection">The connection, not started yet.</param>
    /// <returns>A task that completes when it closed.</returns>
    private static Task Closed(HubConnection connection)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };
        return closed.Task;
    }

    /// <summary>
    /// Lets the sign-ins other tests left run out: a first sign-in on a new device ends none of an earlier one.
    /// </summary>
    private void EndTheOnesOfOtherTests() => app.Clock.Advance(TimeSpan.FromMinutes(61));

    /// <summary>
    /// Reads how often the token of every sign-in was rotated.
    /// </summary>
    /// <returns>The generations by sign-in.</returns>
    private Task<Dictionary<Guid, int>> GenerationsAsync()
        => app.InScopeAsync(static services => services.GetRequiredService<MasterDbContext>().RefreshTokenFamilies
            .ToDictionaryAsync(static f => f.Id, static f => f.Generation, TestContext.Current.CancellationToken));
}
