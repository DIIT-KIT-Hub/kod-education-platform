using System.Net;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The sign-in through the real endpoints and cookies: password, the mandatory authenticator, single-use codes, the
/// lockout and the photo requirement.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SignInTests(OdcApplication app)
{
    [Fact]
    public async Task First_sign_in_enrolls_an_authenticator_and_then_asks_for_its_codes()
    {
        using var first = await app.Accounts.SignInAsync(Demo.Engineer);
        Assert.Equal(Demo.Engineer, first.Context?.User?.Email);
        Assert.NotNull(first.Context?.User?.PhotoId);

        using var second = app.CreateApiClient();
        var login = await second.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.Engineer, app.DemoPassword, RememberMe: false));
        Assert.Equal(LoginResponseDto.TwoFactor, login.Next);
        await app.Accounts.CompleteSecondFactorAsync(second, Demo.Engineer, login.Next);
        Assert.Equal(Demo.Engineer, second.Context?.User?.Email);
    }

    [Fact]
    public async Task An_authenticator_code_works_only_once()
    {
        using var first = await app.Accounts.SignInAsync(Demo.HeadOfIt);

        using var second = app.CreateApiClient();
        await second.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(Demo.HeadOfIt, app.DemoPassword, RememberMe: false));
        using var replayed = await second.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(app.Accounts.LastCode(Demo.HeadOfIt), RememberMe: false));

        Assert.Equal(HttpStatusCode.BadRequest, replayed.StatusCode);
        Assert.Null((await second.RefreshContextAsync()).User);
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_address_get_the_same_answer()
    {
        using var client = app.CreateApiClient();

        using var wrong = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.Clerk, "Not-The-Password-1", RememberMe: false));
        using var unknown = await client.PostAsync("/api/v1/auth/login", new LoginRequestDto("nobody@odc.local", "Not-The-Password-1", RememberMe: false));

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(await Detail(wrong), await Detail(unknown));
    }

    [Fact]
    public async Task A_NUL_character_is_refused_with_400_before_it_reaches_the_database()
    {
        using var anonymous = app.CreateApiClient();
        using var login = await anonymous.PostAsync("/api/v1/auth/login", new LoginRequestDto("nobody\0@example.com", "Not-The-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, login.StatusCode);
        Assert.Equal("invalid_characters", await ApiClient.ProblemCodeAsync(login));

        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var search = await engineer.GetAsync("/api/v1/documents?search=%00");
        Assert.Equal(HttpStatusCode.BadRequest, search.StatusCode);
        Assert.Equal("invalid_characters", await ApiClient.ProblemCodeAsync(search));
    }

    [Theory]
    [InlineData("/app/documents?page=2", "/documents?page=2")]
    [InlineData("/app", "/")]
    [InlineData("/app//evil.example/x", "/")]
    [InlineData("/app/\\evil.example", "/")]
    public async Task Former_addresses_redirect_only_within_the_site(string address, string target)
    {
        using var anonymous = app.CreateApiClient();

        using var response = await anonymous.GetAsync(address);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(target, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Wrong_passwords_slow_down_their_source_and_leave_the_owner_alone()
    {
        using var guesser = app.CreateApiClient();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var wrong = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.LockedOut, "Not-The-Password-1", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        }

        // That client now waits, even with the right password; the owner, from another address, signs in as usual.
        using var delayed = await guesser.PostAsync("/api/v1/auth/login", new LoginRequestDto(Demo.LockedOut, app.DemoPassword, RememberMe: false));
        Assert.Equal(HttpStatusCode.TooManyRequests, delayed.StatusCode);
        Assert.Equal("sign_in_delayed", await ApiClient.ProblemCodeAsync(delayed));
        Assert.Null((await guesser.RefreshContextAsync()).User);

        using var owner = await app.Accounts.SignInAsync(Demo.LockedOut);
        Assert.NotNull(owner.Context?.User);
    }

    [Fact]
    public async Task The_api_waits_for_the_profile_photo()
    {
        // A new account: the demo ones may already have a photo from another test.
        const string email = "no.photo.yet@odc.local";
        using (var admin = await app.Accounts.AdminAsync())
        {
            await UserAdministration.CreateUserAsync(admin, email, "HR", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
            await app.Mailbox.WaitForAsync(email);
        }

        using var client = await app.Accounts.ActivateAsync(email, "Photo-Comes-Later-7", withPhoto: false);

        using var blocked = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        using var signInStillWorks = await client.GetAsync("/api/v1/auth/context");
        Assert.Equal(HttpStatusCode.OK, signInStillWorks.StatusCode);

        await Accounts.EnsurePhotoAsync(client);
        using var allowed = await client.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Requests_without_a_sign_in_are_refused()
    {
        using var client = app.CreateApiClient();

        using var response = await client.GetAsync("/api/v1/documents");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Reads the <c>detail</c> of a problem details answer.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>The detail.</returns>
    private static async Task<string> Detail(HttpResponseMessage response)
    {
        using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return document.RootElement.GetProperty("detail").GetString() ?? string.Empty;
    }
}
