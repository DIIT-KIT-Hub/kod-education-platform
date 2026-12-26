using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using ODC.Modules.Identity.Auth.Activation.Commands.SetActivationPassword;
using ODC.Modules.Identity.Auth.Activation.Commands.StartActivation;
using ODC.Modules.Identity.Auth.Activation.Commands.VerifyActivationCode;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;
using ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;
using ODC.Platform.Infrastructure.Identity.TwoFactor;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// Signs people in through the real endpoints, the way the client does: password, then the authenticator (enrolled at the
/// first sign-in, as the cabinet requires), then the mandatory profile photo. Remembers every authenticator key and the
/// last time step used, and moves the application clock to the next step instead of reusing a code (codes are single-use).
/// </summary>
/// <param name="app">The application.</param>
/// <param name="createClient">Makes the browsers (<see cref="SplitCabinet"/>: theirs reach two hosts); left out, the
/// application does.</param>
public sealed class Accounts(OdcApplication app, Func<ApiClient>? createClient = null)
{
    /// <summary>
    /// The password the tests give to the activated administrator.
    /// </summary>
    public const string AdminPassword = "Admin-Integration-2026";

    /// <summary>
    /// The authenticator of every account that has one: the key and the last time step used.
    /// </summary>
    private readonly ConcurrentDictionary<string, Authenticator> _authenticators = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the activation of the administrator: once per run, the first time a test needs the account.
    /// </summary>
    private Lazy<Task> AdministratorActivation => field ??= new(ActivateAdministratorAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>
    /// Uploads a profile photo when the account has none (the API answers 403 until it has one).
    /// </summary>
    /// <param name="client">The signed-in client.</param>
    /// <returns>A task.</returns>
    public static async Task EnsurePhotoAsync(ApiClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        var context = client.Context ?? await client.RefreshContextAsync();
        if (context.User is null || context.User.PhotoId is not null)
        {
            return;
        }

        using var form = new MultipartFormDataContent { { TestFiles.Part(TestFiles.Png(), "image/png"), "file", "photo.png" } };
        await ApiClient.ExpectAsync(await client.SendAsync(HttpMethod.Put, "/api/v1/profile/photo", form), HttpStatusCode.OK);
        await client.RefreshContextAsync();
    }

    /// <summary>
    /// Signs a demo account in with the demo password.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>A signed-in client with a photo and a fresh antiforgery token.</returns>
    public Task<ApiClient> SignInAsync(string email) => SignInAsync(email, app.DemoPassword);

    /// <summary>
    /// Signs an account in.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="password">The password.</param>
    /// <returns>A signed-in client with a photo and a fresh antiforgery token.</returns>
    public async Task<ApiClient> SignInAsync(string email, string password)
    {
        var client = CreateClient();
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, password, RememberMe: false));
        await CompleteSecondFactorAsync(client, email, login.Next);
        await EnsurePhotoAsync(client);
        return client;
    }

    /// <summary>
    /// Signs the system administrator in, activating the account by e-mail the first time (it is created without a password).
    /// </summary>
    /// <returns>A signed-in client.</returns>
    public async Task<ApiClient> AdminAsync()
    {
        await AdministratorActivation.Value;
        return await SignInAsync(OdcApplication.AdminEmail, AdminPassword);
    }

    /// <summary>
    /// Activates an account that waits for its first password: the e-mailed code, the password, the authenticator and the
    /// photo, as the activation page does.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="password">The password to choose.</param>
    /// <param name="withPhoto">Whether to upload the profile photo too (the last step of the activation page).</param>
    /// <returns>A signed-in client.</returns>
    public async Task<ApiClient> ActivateAsync(string email, string password, bool withPhoto = true)
    {
        var client = CreateClient();
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/activation", new ActivationStartRequestDto(email)), HttpStatusCode.OK, HttpStatusCode.NoContent);
        var code = await app.Mailbox.WaitForCodeAsync(email);
        await client.PostAsync<ActivationVerifiedResponseDto>("/api/v1/auth/activation/code", new ActivationCodeRequestDto(code));
        var login = await client.PostAsync<LoginResponseDto>("/api/v1/auth/activation/password", new NewPasswordRequestDto(password));
        await CompleteSecondFactorAsync(client, email, login.Next);
        if (withPhoto)
        {
            await EnsurePhotoAsync(client);
        }

        return client;
    }

    /// <summary>
    /// Enrolls an authenticator in the middle of a first sign-in (<see cref="SignInStep.Setup"/>) and remembers its key.
    /// </summary>
    /// <param name="client">The client in the middle of signing in.</param>
    /// <param name="email">The e-mail.</param>
    /// <returns>The recovery codes the server handed out.</returns>
    public async Task<IReadOnlyList<string>> EnrollAsync(ApiClient client, string email)
    {
        ArgumentNullException.ThrowIfNull(client);
        var setup = await client.GetAsync<AuthenticatorSetupResponseDto>("/api/v1/auth/login/authenticator");
        _authenticators[email] = new Authenticator(setup.SharedKey);
        return (await client.PostAsync<RecoveryCodesResponseDto>("/api/v1/auth/login/authenticator", new CodeRequestDto(NextCode(email), RememberMe: false))).Codes;
    }

    /// <summary>
    /// Confirms with a fresh code that it is the person (<c>[RequiresStepUp]</c>).
    /// </summary>
    /// <param name="client">The signed-in client.</param>
    /// <param name="email">The person's e-mail.</param>
    /// <returns>A task.</returns>
    public async Task ConfirmAsync(ApiClient client, string email)
    {
        ArgumentNullException.ThrowIfNull(client);
        await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/step-up", new StepUpRequestDto(NextCode(email))), HttpStatusCode.NoContent);
    }

    /// <summary>
    /// Replaces the authenticator of a signed-in person in the profile: a code of the present one, then one of the new.
    /// </summary>
    /// <param name="client">The signed-in client.</param>
    /// <param name="email">The person's e-mail.</param>
    /// <returns>The new recovery codes.</returns>
    public async Task<IReadOnlyList<string>> ReplaceAuthenticatorAsync(ApiClient client, string email)
    {
        ArgumentNullException.ThrowIfNull(client);
        var draft = await client.PostAsync<AuthenticatorDraftDto>("/api/v1/profile/authenticator", new AuthenticatorProofRequestDto(NextCode(email)));
        _authenticators[email] = new Authenticator(draft.Setup.SharedKey);
        using var response = await client.PutAsync("/api/v1/profile/authenticator", new NewAuthenticatorRequestDto(draft.Token, NextCode(email)));
        return (await ApiClient.ReadAsync<RecoveryCodesResponseDto>(response)).Codes;
    }

    /// <summary>
    /// Finishes a sign-in after the password: enrolls an authenticator (<see cref="SignInStep.Setup"/>) or enters its next
    /// code (<see cref="SignInStep.TwoFactor"/>).
    /// </summary>
    /// <param name="client">The client in the middle of signing in.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="next">The step the server asked for.</param>
    /// <returns>A task.</returns>
    public async Task CompleteSecondFactorAsync(ApiClient client, string email, SignInStep next)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (next == SignInStep.Setup)
        {
            await EnrollAsync(client, email);
        }
        else
        {
            Assert.Equal(SignInStep.TwoFactor, next);
            await ApiClient.ExpectAsync(await client.PostAsync("/api/v1/auth/login/two-factor", new CodeRequestDto(NextCode(email), RememberMe: false)), HttpStatusCode.NoContent);
        }

        await client.RefreshContextAsync();
    }

    /// <summary>
    /// The authenticator code for the next unused time step of an account, moving the application clock forward when the
    /// current step was already used.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The six-digit code.</returns>
    public string NextCode(string email)
    {
        var authenticator = _authenticators.TryGetValue(email, out var known)
            ? known
            : throw new InvalidOperationException($"{email} has no authenticator yet.");
        var step = Totp.TimeStep(app.Clock.GetUtcNow());
        if (step <= authenticator.LastStep)
        {
            app.Clock.Advance(Totp.Step * (authenticator.LastStep - step + 1));
            step = Totp.TimeStep(app.Clock.GetUtcNow());
        }

        authenticator.LastStep = step;
        return Totp.Compute(Totp.DecodeBase32(authenticator.Key)!, step).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The authenticator code of a time step that was already used (to test replay protection).
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The code of the last step used.</returns>
    public string LastCode(string email)
    {
        var authenticator = _authenticators[email];
        return Totp.Compute(Totp.DecodeBase32(authenticator.Key)!, authenticator.LastStep).ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Makes a browser.
    /// </summary>
    /// <returns>The browser, signed out.</returns>
    private ApiClient CreateClient() => createClient is null ? app.CreateApiClient() : createClient();

    /// <summary>
    /// Activates the administrator (created without a password) through the e-mailed code.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task ActivateAdministratorAsync()
    {
        using var client = await ActivateAsync(OdcApplication.AdminEmail, AdminPassword);
    }

    /// <summary>
    /// An enrolled authenticator.
    /// </summary>
    /// <param name="key">The shared key (base32).</param>
    private sealed class Authenticator(string key)
    {
        /// <summary>
        /// Gets the shared key.
        /// </summary>
        public string Key { get; } = key;

        /// <summary>
        /// Gets or sets the last time step whose code was used.
        /// </summary>
        public long LastStep { get; set; } = long.MinValue;
    }
}
