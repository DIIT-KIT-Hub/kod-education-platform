using System.Net;
using ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Platform.Shared.Domain.Access;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// An open session is not enough for what gives an account away (audit AUTH-01, AUTH-02), through the real endpoints and
/// cookies: other people's accounts change only after a fresh confirmation, one's own on the card never, the authenticator
/// is replaced in the profile with codes, and after an administrator's reset only by whoever reads the account's mail.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class StepUpTests(OdcApplication app)
{
    [Fact]
    public async Task An_administrator_confirms_again_before_changing_another_account_and_never_changes_their_own_on_the_card()
    {
        const string email = "step.up.person@odc.local";
        var id = await CreateAccountAsync(email);
        using var admin = await app.Accounts.AdminAsync();
        app.Clock.Advance(TimeSpan.FromMinutes(11));

        // The session goes on, the confirmation of the sign-in is over.
        Assert.Equal(OdcApplication.AdminEmail, (await admin.RefreshContextAsync()).User?.Email);
        using (var refused = await admin.PutAsync($"/api/v1/users/{id}/status", new UserStatusRequestDto(false)))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("step_up_required", await ApiClient.ProblemCodeAsync(refused));
        }

        using (var used = await admin.PostAsync("/api/v1/auth/step-up", new StepUpRequestDto(app.Accounts.LastCode(OdcApplication.AdminEmail))))
        {
            Assert.Equal("code_invalid", await ApiClient.ProblemCodeAsync(used));
        }

        await app.Accounts.ConfirmAsync(admin, OdcApplication.AdminEmail);
        await ApiClient.ExpectAsync(await admin.PutAsync($"/api/v1/users/{id}/status", new UserStatusRequestDto(false)), HttpStatusCode.NoContent);

        // One's own password and authenticator are the profile's, confirmed or not.
        var own = admin.Context!.User!.Id;
        using var password = await admin.PostAsync($"/api/v1/users/{own}/password-resets", null);
        Assert.Equal("own_account", await ApiClient.ProblemCodeAsync(password));
        using var authenticator = await admin.DeleteAsync($"/api/v1/users/{own}/authenticator");
        Assert.Equal("own_account", await ApiClient.ProblemCodeAsync(authenticator));
    }

    [Fact]
    public async Task The_owner_replaces_the_authenticator_and_only_this_browser_stays_signed_in()
    {
        const string email = "new.phone@odc.local";
        const string password = "New-Phone-Password-2026";
        await CreateAccountAsync(email);
        using var elsewhere = await app.Accounts.ActivateAsync(email, password);
        using var owner = await app.Accounts.SignInAsync(email, password);

        var codes = await app.Accounts.ReplaceAuthenticatorAsync(owner, email);

        Assert.Equal(10, codes.Count);
        Assert.Equal("До облікового запису КОД підключено новий автентифікатор", (await app.Mailbox.WaitForAsync(email)).Subject);
        Assert.Equal(email, (await owner.RefreshContextAsync()).User?.Email);
        Assert.Null((await elsewhere.RefreshContextAsync()).User);

        // The next sign-in takes a code of the new authenticator.
        using var again = await app.Accounts.SignInAsync(email, password);
        Assert.Equal(email, again.Context?.User?.Email);
    }

    [Fact]
    public async Task After_a_reset_the_password_needs_the_code_e_mailed_to_the_account_before_a_new_authenticator()
    {
        const string email = "reset.authenticator@odc.local";

        // Nothing of the address: a password made of the account's own words is refused (CommonPasswords).
        const string password = "Quiet-Lantern-Harbour-58";
        var id = await CreateAccountAsync(email);
        using (await app.Accounts.ActivateAsync(email, password))
        {
        }

        using (var admin = await app.Accounts.AdminAsync())
        {
            await ApiClient.ExpectAsync(await admin.DeleteAsync($"/api/v1/users/{id}/authenticator"), HttpStatusCode.NoContent);
        }

        Assert.Equal("Автентифікатор КОД скинуто", (await app.Mailbox.WaitForAsync(email)).Subject);
        using var client = app.CreateApiClient();
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        Assert.Equal(SignInStep.Setup, login.Next);
        using (var refused = await client.GetAsync("/api/v1/auth/login/authenticator"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("email_code_required", await ApiClient.ProblemCodeAsync(refused));
        }

        var sent = await client.PostAsync<AuthenticatorCodeSentDto>("/api/v1/auth/login/authenticator/email-code", new AuthenticatorCodeRequestDto(null));
        var code = await app.Mailbox.WaitForCodeAsync(email);
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/login/authenticator/email-code/confirmation", new AuthenticatorCodeConfirmationDto(sent.Token, code)), HttpStatusCode.NoContent);

        await app.Accounts.CompleteSecondFactorAsync(client, email, login.Next);
        Assert.Equal(email, client.Context?.User?.Email);
    }

    /// <summary>
    /// Creates an account waiting for activation in the first organization and takes its invitation out of the mailbox.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> CreateAccountAsync(string email)
    {
        using var admin = await app.Accounts.AdminAsync();
        var id = await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        await app.Mailbox.WaitForAsync(email);
        return id;
    }
}
