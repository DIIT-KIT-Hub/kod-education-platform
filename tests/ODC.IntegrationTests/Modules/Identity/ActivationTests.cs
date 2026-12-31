using System.Net;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Dtos;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The account activation by e-mail: nobody hands out passwords, the first administrator included.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ActivationTests(OdcApplication app)
{
    [Fact]
    public async Task The_first_administrator_activates_the_account_by_email_and_holds_every_permission()
    {
        using var admin = await app.Accounts.AdminAsync();

        var user = admin.Context?.User;
        Assert.Equal(OdcApplication.AdminEmail, user?.Email);
        Assert.Contains("administration.all", user?.Permissions ?? []);
        Assert.Contains("tickets.manage", user?.Permissions ?? []);
    }

    [Fact]
    public async Task A_wrong_code_is_refused_and_the_right_one_still_works()
    {
        const string email = "activation.code@odc.local";
        await CreateAccountAsync(email);

        using var client = app.CreateApiClient();
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK, HttpStatusCode.NoContent);
        var code = await app.Mailbox.WaitForCodeAsync(email);
        var wrong = code == "000000" ? "111111" : "000000";

        using var refused = await client.PostAsync("/api/v1/auth/activation/code", new ActivationCodeRequestDto(wrong));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("activation_invalid", await ApiClient.ProblemCodeAsync(refused));

        using var accepted = await client.PostAsync("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task An_address_without_an_account_gets_the_same_answer_and_no_email()
    {
        using var client = app.CreateApiClient();

        using var unknown = await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto("ghost@odc.local"));
        using var active = await app.CreateApiClient().PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(Demo.Engineer));

        Assert.Equal(active.StatusCode, unknown.StatusCode);
        Assert.Equal(
            await unknown.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
            (await active.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Replace(Demo.Engineer, "ghost@odc.local", StringComparison.Ordinal));
        await app.MailSettledAsync();
        Assert.False(app.Mailbox.HasMailTo("ghost@odc.local"));

        // Other tests write to the engineer too: only a code is what must not come (review R7-F03).
        Assert.False(app.Mailbox.HasMailTo(Demo.Engineer, "Код активації"));
    }

    [Fact]
    public async Task A_browser_reads_where_its_activation_stands_and_may_give_it_up()
    {
        const string email = "activation.status@odc.local";
        await CreateAccountAsync(email);
        using var client = app.CreateApiClient();
        using var none = await client.GetAsync("/api/v1/auth/activation");
        Assert.Equal("no_activation", await ApiClient.ProblemCodeAsync(none));

        var started = await client.PostAsync<ActivationStatusResponseDto>("/api/v1/auth/activation", new ActivationStartRequestDto(email));
        await app.Mailbox.WaitForCodeAsync(email);
        var status = await client.GetAsync<ActivationStatusResponseDto>("/api/v1/auth/activation");

        Assert.Equal((ActivationStage.Code, email), (started.Stage, started.Email));
        Assert.Equal((ActivationStage.Code, email), (status.Stage, status.Email));
        Assert.InRange(status.ResendAfterSeconds, 1, 60);
        await ApiClient.ExpectAsync(await client.DeleteAsync("/api/v1/auth/activation"), HttpStatusCode.NoContent);
        using var gone = await client.GetAsync("/api/v1/auth/activation");
        Assert.Equal("no_activation", await ApiClient.ProblemCodeAsync(gone));
        using var invalid = await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto("not an address"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Only_the_browser_that_entered_the_code_is_told_whose_password_it_sets()
    {
        const string email = "activation.named@odc.local";
        await CreateAccountAsync(email);
        using var owner = app.CreateApiClient();
        await ApiClient.ExpectAsync(await owner.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);
        var code = await app.Mailbox.WaitForCodeAsync(email);
        using var stranger = app.CreateApiClient();
        await ApiClient.ExpectAsync(await stranger.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);

        var verified = await owner.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        var reloaded = await owner.GetAsync<ActivationStatusResponseDto>("/api/v1/auth/activation");

        Assert.Equal(email, verified.Email);
        Assert.Equal((ActivationStage.Password, email), (reloaded.Stage, reloaded.Email));

        // The other browser never reaches the password step, and one that began nothing is told nothing at all.
        Assert.NotEqual(ActivationStage.Password, (await stranger.GetAsync<ActivationStatusResponseDto>("/api/v1/auth/activation")).Stage);
        using var nobody = app.CreateApiClient();
        using var none = await nobody.GetAsync("/api/v1/auth/activation");
        Assert.Equal("no_activation", await ApiClient.ProblemCodeAsync(none));
    }

    [Fact]
    public async Task An_account_without_a_position_finishes_its_activation_with_the_photo()
    {
        // A platform administrator may create an account with no position (it works nowhere yet): its owner still
        // activates it to the end, although no organization's database is theirs.
        const string email = "activation.nowhere@odc.local";
        using (var admin = await app.Accounts.AdminAsync())
        {
            await admin.PostAsync<UserIdResponseDto>("/api/v1/users", new UserFormDto(email, "Без", "Посади", null, null, [], [], []));
        }

        await app.Mailbox.WaitForAsync(email);
        using var client = await app.Accounts.ActivateAsync(email, "Nowhere-Lantern-Harbour-26");
        await client.RefreshContextAsync();

        Assert.NotNull(client.Context?.User?.PhotoId);
    }

    [Fact]
    public async Task Another_browser_asking_for_the_same_address_cannot_use_up_the_owners_attempts()
    {
        // Review R1-N01: a second browser asking during the pause between codes got a ticket to the owner's request: it
        // could use up its attempts. It gets a request with attempts of its own now.
        const string email = "own.request@odc.local";
        await CreateAccountAsync(email);
        using var owner = app.CreateApiClient();
        await ApiClient.ExpectAsync(await owner.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);
        var code = await app.Mailbox.WaitForCodeAsync(email);
        var wrong = code == "000000" ? "111111" : "000000";

        using var stranger = app.CreateApiClient();
        await ApiClient.ExpectAsync(await stranger.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);
        for (var i = 0; i < 4; i++)
        {
            using var guess = await stranger.PostAsync("/api/v1/auth/activation/code", new ActivationCodeRequestDto(wrong));
            Assert.Equal("activation_invalid", await ApiClient.ProblemCodeAsync(guess));
        }

        using var last = await stranger.PostAsync("/api/v1/auth/activation/code", new ActivationCodeRequestDto(wrong));
        Assert.Equal("activation_expired", await ApiClient.ProblemCodeAsync(last));

        await app.MailSettledAsync();
        Assert.False(app.Mailbox.HasMailTo(email));
        await owner.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
    }

    [Fact]
    public async Task The_owner_who_asks_second_enters_the_code_the_first_request_brought()
    {
        // Review R1-Q04: someone else (or the owner's phone) asked first; the owner's browser asking within the pause got a
        // request no code matched while the e-mail held the code of the first one.
        const string email = "asks.second@odc.local";
        await CreateAccountAsync(email);
        using var first = app.CreateApiClient();
        await ApiClient.ExpectAsync(await first.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);
        var code = await app.Mailbox.WaitForCodeAsync(email);

        using var owner = app.CreateApiClient();
        await ApiClient.ExpectAsync(await owner.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK);
        await owner.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        var login = await owner.PostAsync<LoginResponseDto>("/api/v1/auth/activation/password", new NewPasswordRequestDto("Asks-Second-Owner-4"));
        Assert.Equal(SignInStep.Setup, login.Next);

        // The code is spent for the browser that asked first.
        using var late = await first.PostAsync("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        Assert.Equal("activation_invalid", await ApiClient.ProblemCodeAsync(late));
        await app.MailSettledAsync();
        Assert.False(app.Mailbox.HasMailTo(email));
    }

    /// <summary>
    /// Creates an account waiting for activation in the first organization (the administrator's form) and takes its
    /// invitation out of the mailbox.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>A task.</returns>
    private async Task CreateAccountAsync(string email)
    {
        using var admin = await app.Accounts.AdminAsync();
        await UserAdministration.CreateUserAsync(admin, email, "ORG", ODC.Platform.Shared.Domain.Access.SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
    }
}
