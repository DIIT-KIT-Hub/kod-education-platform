using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Commands.CompleteSignIn;
using ODC.Modules.Identity.Auth.Commands.ConfirmAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;
using ODC.Modules.Identity.Auth.Commands.SendAuthenticatorCode;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Commands.SignInWithPasskey;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Queries.GetAuthenticatorKey;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Services;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// No session outlives an administrator's change (review R1-Z01), on PostgreSQL with the real sign-in manager, both token
/// handlers and the real use cases of the second step: a password reset, an end of all sessions or a block that comes at
/// any moment of a sign-in — before its code is checked, between the check and the session, during the enrolment — or of a
/// request that re-issues the tokens of its browser leaves no session behind, while the request's own changes go on — two at
/// once too (review R1-A03) —, and a change of the person's own account by a request whose sign-in was ended meanwhile
/// saves nothing (review R1-A02).
/// </summary>
public sealed class SignInSessionTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The password of the account.
    /// </summary>
    private const string Password = "Correct-Horse-Battery-9";

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The folder of the signing key.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Runs something around the saves of an account.
    /// </summary>
    private readonly AccountSaveHook _hook = new();

    /// <summary>
    /// Runs something as a password is compared.
    /// </summary>
    private readonly HookedHasher _hasher = new();

    /// <summary>
    /// The cookies of the person's browser.
    /// </summary>
    private readonly Dictionary<string, string> _cookies = [];

    /// <summary>
    /// The services, one scope per request.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The address the requests come from, or <see langword="null"/>.
    /// </summary>
    private string? _address;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignInSessionTests"/> class on an emptied test database.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public SignInSessionTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MasterDbContext>(options =>
        {
            database.UseMaster(options);
            options.AddInterceptors(_hook);
        });
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton<LogThrottle>();
        services.AddIdentityCore<User>(static options =>
            {
                options.ClaimsIdentity.UserIdClaimType = AppClaimTypes.Subject;
                options.ClaimsIdentity.UserNameClaimType = AppClaimTypes.Name;
                options.ClaimsIdentity.EmailClaimType = AppClaimTypes.Email;
                options.ClaimsIdentity.RoleClaimType = AppClaimTypes.Role;
                options.User.RequireUniqueEmail = true;
            })
            .AddEntityFrameworkStores<MasterDbContext>()
            .AddUserStore<ProtectedUserStore>()
            .AddUserManager<CabinetUserManager>()
            .AddSignInManager<AppSignInManager>()
            .AddClaimsPrincipalFactory<AppUserClaimsPrincipalFactory>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<ReplayProtectedAuthenticatorTokenProvider>(TokenOptions.DefaultAuthenticatorProvider);
        services.AddHttpContextAccessor();
        services.AddAuthentication(JwtDefaults.AuthenticationScheme)
            .AddScheme<JwtAuthenticationOptions, JwtAuthenticationHandler>(JwtDefaults.AuthenticationScheme, null)
            .AddScheme<AuthenticationSchemeOptions, TwoFactorJwtHandler>(IdentityConstants.TwoFactorUserIdScheme, null);
        services.AddSingleton<IHostEnvironment>(_folder.Environment);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<UserTokenProtector>();
        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton(static p => new JwtVerificationKeys(p.GetRequiredService<JwtSigningKey>()));
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<SignInStandings>();
        services.AddSingleton<RefreshTokenStore>();
        services.AddSingleton<TokenCookies>();
        services.AddSingleton<DeviceChallenges>();
        services.AddScoped<SignInCookies>();
        services.AddScoped<ISignInRenewals, LocalSignInRenewals>();
        services.AddScoped<SignInRenewal>();
        services.AddSingleton<TwoFactorRedemptions>();
        services.AddSingleton<SignInGuardStore>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<AccountLockout>();
        services.AddScoped<AccountSaves>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        services.AddSingleton<IAccountPermissions>(new NoPermissions());
        services.AddScoped<KnownDevices>();
        services.AddScoped<SignInFlow>();
        services.AddOptions<SignInThrottleOptions>();
        services.AddSingleton(static _ => new PasswordLane(1, 1));
        services.AddSingleton<SignInThrottle>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<SignInHandler>();
        services.AddOptions<LdapOptions>();
        services.AddSingleton<ILdapClient>(new FakeDirectory());
        services.AddSingleton<LdapLane>();
        services.AddSingleton<SsoSecrets>();
        services.AddScoped<SsoAccounts>();
        services.AddScoped<DirectoryAccounts>();
        services.AddScoped<DirectorySignIn>();
        services.AddSingleton<IPasswordHasher<User>>(_hasher);
        services.AddScoped<PasskeyCeremonies>();
        services.AddSingleton<IPasskeyHandler<User>>(new RefusingPasskeys());
        services.AddScoped<CompleteSignInWithAuthenticatorHandler>();
        services.AddScoped<CompleteSignInWithRecoveryCodeHandler>();
        services.AddScoped<EnrollAuthenticatorHandler>();
        services.AddScoped<GetAuthenticatorKeyHandler>();
        services.AddScoped<SendAuthenticatorCodeHandler>();
        services.AddScoped<ConfirmAuthenticatorCodeHandler>();
        services.AddSingleton<EmailConfirmations>();
        services.Configure<EmailOptions>(static options =>
        {
            options.PickupDirectory = "not-used-by-these-tests";
            options.SiteUrl = "https://odc.test";
        });
        services.AddSingleton<EmailQueue>();
        services.AddScoped<DeliveredMessage>();
        services.AddScoped<EmailWakeInterceptor>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        _audit.Register(services);
        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// What an administrator does to the account.
    /// </summary>
    public enum Change
    {
        /// <summary>
        /// The password is reset.
        /// </summary>
        PasswordReset,

        /// <summary>
        /// All sessions are ended.
        /// </summary>
        SessionsEnded,

        /// <summary>
        /// The account is blocked.
        /// </summary>
        Blocked,
    }

    /// <summary>
    /// What a person changes in their own account.
    /// </summary>
    public enum OwnChange
    {
        /// <summary>
        /// The address they sign in with.
        /// </summary>
        Email,

        /// <summary>
        /// The taxpayer number.
        /// </summary>
        TaxNumber,

        /// <summary>
        /// The password.
        /// </summary>
        Password,

        /// <summary>
        /// The recovery codes.
        /// </summary>
        RecoveryCodes,

        /// <summary>
        /// The authenticator.
        /// </summary>
        Authenticator,

        /// <summary>
        /// The sign-ins of the other browsers.
        /// </summary>
        OtherSessions,

        /// <summary>
        /// Nothing yet: the code of the authenticator that confirms a change.
        /// </summary>
        ConfirmationCode,
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task A_sign_in_with_the_authenticator_or_a_recovery_code_begins_one_session_bound_to_the_accounts_stamp()
    {
        var (id, secret, codes) = await EnrolledAsync();

        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        Assert.Equal((await StoredAsync(id)).SecurityStamp, Assert.Single(await FamiliesAsync()).SecurityStamp);
        Assert.Contains(JwtDefaults.AccessTokenCookie, _cookies.Keys);

        // A new sign-in of the same browser ends the session it had.
        await EnterPasswordAsync(id);
        Assert.True((await CompleteWithRecoveryCodeAsync(codes[0])).IsSuccess);
        Assert.Single(await FamiliesAsync());
        Assert.True(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(Change.PasswordReset, false)]
    [InlineData(Change.PasswordReset, true)]
    [InlineData(Change.SessionsEnded, false)]
    [InlineData(Change.SessionsEnded, true)]
    [InlineData(Change.Blocked, false)]
    [InlineData(Change.Blocked, true)]
    public async Task A_right_code_issues_no_session_when_the_account_was_changed_meanwhile(Change change, bool afterTheCheck)
    {
        // Before the check's own save: it loses the race, reads the account again — with the administrator's new stamp, which
        // the sign-in took for its own — and went on. After it: the request still holds the account as it was, and only the
        // condition on the row of the account refuses the session.
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        _hook.Around(1, afterTheCheck, () => ChangeAsync(id, change));

        var result = await CompleteAsync(secret);

        Assert.True(_hook.Ran);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, result.Error?.Code);
        Assert.Empty(await FamiliesAsync());
        Assert.DoesNotContain(JwtDefaults.AccessTokenCookie, _cookies.Keys);
        Assert.DoesNotContain(JwtDefaults.RefreshTokenCookie, _cookies.Keys);
        Assert.DoesNotContain(_audit.Entries, static e => e.Action == AuditActions.SignIn);
        var stored = await StoredAsync(id);
        Assert.Null(stored.LastSignInAt);
        Assert.Equal(0, stored.AccessFailedCount);
    }

    [Fact]
    public async Task A_wrong_password_is_audited_though_the_client_hung_up_while_it_was_compared()
    {
        // Review R1-C01: four attempts whose connection was closed at once were counted and left nothing in the trail.
        var email = (await StoredAsync(await CreateAsync())).Email;
        using var client = new CancellationTokenSource();
        _hasher.During = client.Cancel;

        var result = await HangUpAsync<SignInHandler, Result<ODC.Modules.Identity.Auth.Dtos.LoginResponseDto>>(client, (handler, token) => handler.HandleAsync(new SignInCommand(email, "Wrong-Password-1", false), token));

        Assert.False(result.IsSuccess);
        Assert.True(client.IsCancellationRequested);
        Assert.Equal(AuditActions.SignInFailed, Assert.Single(await TrailAsync()).Action);
    }

    [Fact]
    public async Task A_guess_at_an_unknown_address_is_audited_though_the_client_hung_up()
    {
        using var client = new CancellationTokenSource();

        Assert.False((await HangUpAsync<SignInHandler, Result<ODC.Modules.Identity.Auth.Dtos.LoginResponseDto>>(client, (handler, token) => handler.HandleAsync(new SignInCommand("nobody@example.com", "Wrong-Password-1", false), token))).IsSuccess);

        Assert.Equal(AuditActions.SignInFailed, Assert.Single(await TrailAsync()).Action);
    }

    [Fact]
    public async Task A_wrong_second_factor_is_audited_though_the_client_hung_up()
    {
        var (id, _, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        using var first = new CancellationTokenSource();
        Assert.False((await HangUpAsync<CompleteSignInWithAuthenticatorHandler, Result>(first, static (handler, token) => handler.HandleAsync(new CompleteSignInWithAuthenticatorCommand("x", false), token))).IsSuccess);
        using var second = new CancellationTokenSource();
        Assert.False((await HangUpAsync<CompleteSignInWithRecoveryCodeHandler, Result>(second, static (handler, token) => handler.HandleAsync(new CompleteSignInWithRecoveryCodeCommand("x"), token))).IsSuccess);

        Assert.Equal([AuditActions.SignInFailed, AuditActions.SignInFailed], (await TrailAsync()).Select(static e => e.Action));
    }

    [Fact]
    public async Task A_refused_passkey_is_audited_though_the_client_hung_up()
    {
        await RequestAsync("POST", static services =>
        {
            services.GetRequiredService<PasskeyCeremonies>().Begin(ODC.Modules.Identity.Auth.Dtos.PasskeyCeremony.SignIn, Guid.Empty, "state");
            return Task.FromResult(true);
        });
        using var client = new CancellationTokenSource();

        // Gone before the refusal: the check itself is what the client waits for.
        RefusingPasskeys.During.Value = client.Cancel;
        Assert.False((await HangUpAsync<SignInWithPasskeyHandler, Result>(client, static (handler, token) => handler.HandleAsync(new SignInWithPasskeyCommand("{}", false), token))).IsSuccess);

        Assert.True(client.IsCancellationRequested);
        Assert.Equal(AuditActions.SignInFailed, Assert.Single(await TrailAsync()).Action);
    }

    [Fact]
    public async Task A_right_code_whose_client_hung_up_begins_the_sign_in_and_is_audited()
    {
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        using var client = new CancellationTokenSource();

        // Right after the code was used up.
        _hook.Around(1, after: true, client.CancelAsync);
        Assert.True((await HangUpAsync<CompleteSignInWithAuthenticatorHandler, Result>(client, (handler, token) => handler.HandleAsync(new CompleteSignInWithAuthenticatorCommand(Code(secret), false), token))).IsSuccess);

        Assert.True(_hook.Ran);
        Assert.Single(await FamiliesAsync());
        Assert.NotNull((await StoredAsync(id)).LastSignInAt);
        Assert.Contains(AuditActions.SignIn, _audit.Actions());
    }

    [Fact]
    public async Task A_flood_of_strangers_keeps_nobody_from_signing_in_on_their_own_browser()
    {
        // Review R1-C06: every turn of the hashing is taken by anonymous sign-ins.
        var id = await SignedInAsync();
        var email = (await StoredAsync(id)).Email;
        using var stranger = await _services.GetRequiredService<PasswordLane>().EnterAsync(Token);
        Assert.NotNull(stranger);

        Assert.True((await SignInAsync(email, Password)).IsSuccess);

        // A browser the account does not know waits with the others.
        _cookies.Clear();
        Assert.Equal(PasswordLane.BusyCode, (await SignInAsync(email, Password)).Error!.Code);
    }

    [Fact]
    public async Task A_device_that_guessed_too_often_loses_the_turns_kept_for_known_ones()
    {
        var id = await SignedInAsync();
        var email = (await StoredAsync(id)).Email;
        for (var i = 0; i < new SignInThrottleOptions().KnownDeviceLockThreshold; i++)
        {
            Assert.False((await SignInAsync(email, "Wrong-Password-" + i)).IsSuccess);
        }

        using var stranger = await _services.GetRequiredService<PasswordLane>().EnterAsync(Token);
        Assert.NotNull(stranger);

        Assert.Equal(PasswordLane.BusyCode, (await SignInAsync(email, Password)).Error!.Code);
    }

    [Fact]
    public async Task A_recovery_code_is_not_used_up_by_a_sign_in_that_was_ended_meanwhile()
    {
        var (id, _, codes) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        _hook.Around(1, after: false, () => ChangeAsync(id, Change.SessionsEnded));

        var result = await CompleteWithRecoveryCodeAsync(codes[0]);

        Assert.True(_hook.Ran);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, result.Error?.Code);
        Assert.Empty(await FamiliesAsync());
        await using var scope = _services.CreateAsyncScope();
        Assert.Equal(codes.Count, await scope.ServiceProvider.GetRequiredService<IIdentityService>().CountRecoveryCodesAsync(await StoredAsync(id)));
    }

    [Fact]
    public async Task A_password_checked_on_an_account_changed_since_opens_a_second_step_that_is_over()
    {
        // The pending sign-in is bound to the account the password was checked on, not to the stamp the database holds when
        // its token is written.
        var (id, secret, _) = await EnrolledAsync();
        await RequestAsync("POST", async services =>
        {
            var checkedOn = await StoredAsync(id);
            await ChangeAsync(id, Change.SessionsEnded);
            var signIn = await services.GetRequiredService<SignInManager<User>>().PasswordSignInAsync(checkedOn, Password, isPersistent: false, lockoutOnFailure: false);
            Assert.True(signIn.RequiresTwoFactor);
            return true;
        });

        Assert.Equal(SignInFlow.NoPendingSignIn().Code, (await CompleteAsync(secret)).Error?.Code);
        Assert.Empty(await FamiliesAsync());
    }

    [Fact]
    public async Task An_enrolment_signs_in_under_the_stamp_it_set_itself()
    {
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var before = (await StoredAsync(id)).SecurityStamp;

        var result = await EnrollAsync(await DraftAsync());

        Assert.Equal(10, result.Ok().Codes.Count);
        var stored = await StoredAsync(id);
        Assert.True(stored.TwoFactorEnabled);
        Assert.NotEqual(before, stored.SecurityStamp);
        Assert.Equal(stored.SecurityStamp, Assert.Single(await FamiliesAsync()).SecurityStamp);
        Assert.Equal([AuditActions.AuthenticatorEnrolled, AuditActions.SignIn], _audit.Actions());
    }

    [Fact]
    public async Task After_a_reset_of_the_authenticator_the_password_alone_connects_no_new_one()
    {
        // Audit AUTH-02: whoever knew the password connected an authenticator of their own once an administrator had reset
        // the owner's.
        var (id, _, _) = await EnrolledAsync();
        await ResetAuthenticatorAsync(id);
        await EnterPasswordAsync(id);

        Assert.Equal("email_code_required", (await SetupAsync()).Error?.Code);
        Assert.Equal("email_code_required", (await EnrollAsync("JBSWY3DPEHPK3PXP")).Error?.Code);
        Assert.False((await StoredAsync(id)).TwoFactorEnabled);

        // The code goes to the address of the account and names nobody.
        var sent = (await SendCodeAsync()).Ok();
        var mail = Assert.Single(await MailsAsync());
        Assert.Equal(("person@example.com", string.Empty), (mail.To, mail.ToName));
        Assert.DoesNotContain("Особа", mail.Text, StringComparison.Ordinal);
        var code = CodeIn(mail);
        Assert.Equal(EmailCodeRefusal.WrongCode, (await ConfirmCodeAsync(sent.Token, code == "000000" ? "000001" : "000000")).Error?.Code);
        Assert.Equal("email_code_required", (await SetupAsync()).Error?.Code);
        Assert.True((await ConfirmCodeAsync(sent.Token, code)).IsSuccess);
        var setup = await SetupAsync();
        Assert.True(setup.IsSuccess, setup.Error?.Message);

        // The proof belongs to this sign-in: another browser with the password proves nothing by it.
        var proven = new Dictionary<string, string>(_cookies);
        _cookies.Clear();
        await EnterPasswordAsync(id);
        Assert.Equal("email_code_required", (await SetupAsync()).Error?.Code);
        _cookies.Clear();
        foreach (var (name, value) in proven)
        {
            _cookies[name] = value;
        }

        Assert.True((await EnrollAsync(await DraftAsync())).IsSuccess);
        var stored = await StoredAsync(id);
        Assert.True(stored.TwoFactorEnabled);
        Assert.Null(stored.AuthenticatorResetAt);
        Assert.Single(await FamiliesAsync());
    }

    [Fact]
    public async Task The_codes_of_an_enrolment_are_limited_and_wrong_ones_never_lock_the_second_factor()
    {
        var (id, _, _) = await EnrolledAsync();
        await ResetAuthenticatorAsync(id);
        await EnterPasswordAsync(id);
        var sent = (await SendCodeAsync()).Ok();
        var code = CodeIn(Assert.Single(await MailsAsync()));
        for (var i = 0; i < EmailCodeRefusal.Limits.Threshold; i++)
        {
            Assert.Equal(EmailCodeRefusal.WrongCode, (await ConfirmCodeAsync(sent.Token, code == "000000" ? "000001" : "000000")).Error?.Code);
        }

        Assert.Equal(StepUpRefusal.TooManyAttemptsCode, (await ConfirmCodeAsync(sent.Token, code)).Error?.Code);
        var stored = await StoredAsync(id);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.Null(stored.LockoutEnd);

        // The e-mails are few too, and an unknown token opens nothing.
        for (var i = 1; i < SendAuthenticatorCodeHandler.MailLimits.Threshold; i++)
        {
            Assert.True((await SendCodeAsync(sent.Token)).IsSuccess);
        }

        Assert.Equal("too_many_codes", (await SendCodeAsync(sent.Token)).Error?.Code);
        Assert.Equal(SendAuthenticatorCodeHandler.MailLimits.Threshold, await EmailsAsync());
        Assert.Equal(EmailCodeRefusal.StaleCode, (await ConfirmCodeAsync("nonsense", code)).Error?.Code);
    }

    [Fact]
    public async Task A_stranger_who_knows_the_password_uses_up_neither_the_owners_codes_nor_their_e_mails()
    {
        // Review SF-4: the limits were the account's alone, so five wrong codes an hour kept the owner out for good.
        var (id, _, _) = await EnrolledAsync();
        await ResetAuthenticatorAsync(id);
        _address = "203.0.113.7";
        await EnterPasswordAsync(id);
        var token = (await SendCodeAsync()).Ok().Token;
        for (var i = 1; i < SendAuthenticatorCodeHandler.MailLimits.Threshold; i++)
        {
            Assert.True((await SendCodeAsync(token)).IsSuccess);
        }

        Assert.Equal("too_many_codes", (await SendCodeAsync(token)).Error?.Code);
        await WrongCodesAsync(token, EmailCodeRefusal.Limits.Threshold);
        Assert.Equal(StepUpRefusal.TooManyAttemptsCode, (await ConfirmCodeAsync(token, "x")).Error?.Code);

        // The owner, on another network.
        _address = "198.51.100.20";
        _cookies.Clear();
        await EnterPasswordAsync(id);
        var sent = await SendCodeAsync();
        Assert.True(sent.IsSuccess, sent.Error?.Message);
        await WrongCodesAsync(sent.Ok().Token, 1);
        Assert.Equal(EmailCodeRefusal.WrongCode, (await ConfirmCodeAsync(sent.Ok().Token, "x")).Error?.Code);
    }

    [Fact]
    public async Task The_codes_of_an_enrolment_have_a_ceiling_over_every_network_until_an_administrator_helps()
    {
        var (id, _, _) = await EnrolledAsync();
        await ResetAuthenticatorAsync(id);
        await EnterPasswordAsync(id);
        var token = (await SendCodeAsync()).Ok().Token;
        for (var i = 0; i < ConfirmAuthenticatorCodeHandler.Ceiling.Threshold; i++)
        {
            _address = $"203.0.113.{i / 4}";
            await WrongCodesAsync(token, 1);
        }

        _address = "198.51.100.20";
        Assert.Equal(StepUpRefusal.TooManyAttemptsCode, (await ConfirmCodeAsync(token, "x")).Error?.Code);

        // An unlock and a new reset each begin the counts anew; the reset ends the pending sign-in too.
        await using (var scope = _services.CreateAsyncScope())
        {
            var user = (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
            await scope.ServiceProvider.GetRequiredService<IIdentityService>().UnlockAsync(user);
        }

        await WrongCodesAsync(token, EmailCodeRefusal.Limits.Threshold);
        Assert.Equal(StepUpRefusal.TooManyAttemptsCode, (await ConfirmCodeAsync(token, "x")).Error?.Code);
        await ResetAuthenticatorAsync(id);
        _cookies.Clear();
        await EnterPasswordAsync(id);
        await WrongCodesAsync((await SendCodeAsync()).Ok().Token, 1);
    }

    [Fact]
    public async Task An_account_whose_authenticator_nobody_reset_connects_its_first_one_without_a_letter()
    {
        var id = await CreateAsync();
        await EnterPasswordAsync(id);

        Assert.True((await SetupAsync()).IsSuccess);
        Assert.Equal("no_pending_sign_in", (await SendCodeAsync()).Error?.Code);
        Assert.True((await EnrollAsync(await DraftAsync())).IsSuccess);
        Assert.Equal(0, await EmailsAsync());
    }

    [Fact]
    public async Task The_owner_is_told_of_an_authenticator_connected_after_a_reset()
    {
        // Audit AUTH-03: the notice and the entry are written by the save that enables the authenticator.
        var id = await SignedInAsync();
        await ResetAuthenticatorAsync(id);
        _cookies.Clear();
        await EnterPasswordAsync(id);
        var sent = (await SendCodeAsync()).Ok();
        var code = CodeIn(Assert.Single(await MailsAsync()));
        Assert.True((await ConfirmCodeAsync(sent.Token, code)).IsSuccess);

        // The time step of the sign-in above is used up.
        _clock.Advance(Totp.Step);
        Assert.True((await EnrollAsync(await DraftAsync())).IsSuccess);

        var notice = Assert.Single(await MailsAsync(), static m => m.Subject == "До облікового запису КОД підключено новий автентифікатор");
        Assert.Equal("person@example.com", notice.To);
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.AuthenticatorEnrolled);
    }

    [Fact]
    public async Task A_wrong_code_after_the_right_password_is_told_to_the_owner_once_a_day_and_never_of_their_own_browser()
    {
        // Audit AUTH-03: whoever knew the password tried codes for days, and the owner learned of it only from a lock.
        var id = await SignedInAsync();
        await EnterPasswordAsync(id);
        Assert.False((await CompleteAsync(new byte[20])).IsSuccess);
        Assert.Equal(0, await EmailsAsync());

        _cookies.Clear();
        await EnterPasswordAsync(id);
        Assert.False((await CompleteAsync(new byte[20])).IsSuccess);
        Assert.False((await CompleteAsync(new byte[20])).IsSuccess);
        Assert.Equal(["Невдала спроба входу до КОД із Вашим паролем"], (await MailsAsync()).Select(static m => m.Subject));

        _clock.Advance(AccountLockout.WrongCodeNoticeInterval);
        _cookies.Clear();
        await EnterPasswordAsync(id);
        Assert.False((await CompleteAsync(new byte[20])).IsSuccess);
        Assert.Equal(2, await EmailsAsync());
    }

    [Fact]
    public async Task A_recovery_code_used_to_sign_in_is_told_to_the_owner()
    {
        var (id, _, codes) = await EnrolledAsync();
        await EnterPasswordAsync(id);

        Assert.True((await CompleteWithRecoveryCodeAsync(codes[0])).IsSuccess);

        var notice = Assert.Single(await MailsAsync());
        Assert.Equal(("person@example.com", "Використано резервний код КОД"), (notice.To, notice.Subject));
        Assert.Contains("9", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(codes[0], notice.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(1, true, true)]
    [InlineData(2, true, true)]
    public async Task An_enrolment_issues_no_session_when_the_sessions_were_ended_at_any_of_its_steps(int save, bool after, bool enabled)
    {
        // The saves of the account: the key with its used code and the second factor, then the recovery codes.
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var key = await DraftAsync();
        _hook.Around(save, after, () => ChangeAsync(id, Change.SessionsEnded));

        var result = await EnrollAsync(key);

        Assert.True(_hook.Ran);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, result.Error?.Code);
        Assert.Empty(await FamiliesAsync());
        Assert.DoesNotContain(JwtDefaults.AccessTokenCookie, _cookies.Keys);
        Assert.Equal(enabled, (await StoredAsync(id)).TwoFactorEnabled);
    }

    [Fact]
    public async Task A_draft_key_never_replaces_the_authenticator_another_sign_in_has_just_enrolled()
    {
        // Review R1-Z03: the save of the key lost the race to the other sign-in's enrolment and was made again on top of it.
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var key = await DraftAsync();
        string? enrolled = null;
        _hook.Around(1, after: false, async () => enrolled = await EnrollElsewhereAsync(id, enable: true));

        var result = await EnrollAsync(key);

        Assert.True(_hook.Ran);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, result.Error?.Code);
        Assert.Equal(enrolled, await KeyAsync(id));
        Assert.True((await StoredAsync(id)).TwoFactorEnabled);
        Assert.Empty(await FamiliesAsync());
    }

    [Fact]
    public async Task An_authenticator_is_enabled_only_with_the_key_its_code_was_checked_against()
    {
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var key = await DraftAsync();
        _hook.Around(1, after: false, () => EnrollElsewhereAsync(id, enable: false));

        var result = await EnrollAsync(key);

        // Whatever key the account got meanwhile, the enabling save writes the one whose code was right.
        Assert.True(_hook.Ran);
        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(key, await KeyAsync(id));
        Assert.True((await StoredAsync(id)).TwoFactorEnabled);
    }

    [Fact]
    public async Task The_key_of_an_authenticator_reaches_the_account_only_with_its_first_right_code()
    {
        // Review SF-8: the draft was saved before its code was checked, so a password alone replaced the key of the account.
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var key = await DraftAsync();

        Assert.Equal(ErrorType.Validation, (await EnrollAsync(key, new byte[20])).Failure());
        Assert.Empty(await TokensAsync(id));
        Assert.Equal(1, (await StoredAsync(id)).AccessFailedCount);

        Assert.True((await EnrollAsync(key)).IsSuccess);
        Assert.Equal(key, await KeyAsync(id));

        // The code that connected it is used up.
        _cookies.Clear();
        await EnterPasswordAsync(id);
        Assert.False((await CompleteAsync(Totp.DecodeBase32(key)!)).IsSuccess);
        _clock.Advance(Totp.Step);
        Assert.True((await CompleteAsync(Totp.DecodeBase32(key)!)).IsSuccess);
    }

    [Fact]
    public async Task The_requests_own_changes_of_the_stamp_keep_this_browser_signed_in()
    {
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync()).Id;

        // A new password and, in one request more, two changes on top of each other; then a change of no stamp at all.
        await ContinueAsync(id, static (identity, user) => identity.ChangePasswordAsync(user, Password, "Another-Strong-Pass-77"));
        await ContinueAsync(id, static async (identity, user) =>
        {
            await identity.InvalidateSessionsAsync(user);
            await identity.InvalidateSessionsAsync(user);
        });
        await ContinueAsync(id, static (_, _) => Task.CompletedTask);

        var current = Assert.Single(await FamiliesAsync());
        Assert.Equal(family, current.Id);
        Assert.Equal((await StoredAsync(id)).SecurityStamp, current.SecurityStamp);
        Assert.True(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_sign_in_ended_during_a_request_is_not_continued_by_it(bool ownChange, bool afterIt)
    {
        // The administrator ends the sessions between the authentication of the request and the new tokens: before its own
        // change (which is then made on top of the administrator's stamp) or after it (the request holds a stale account).
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync());
        var cookies = _cookies[JwtDefaults.AccessTokenCookie];

        await ContinueAsync(
            id,
            async (identity, user) =>
            {
                if (!afterIt)
                {
                    await ChangeAsync(id, Change.SessionsEnded);
                }

                if (ownChange)
                {
                    await identity.InvalidateSessionsAsync(user);
                }

                if (afterIt)
                {
                    await ChangeAsync(id, Change.SessionsEnded);
                }
            });

        // No new family, the old one still bound to the ended stamp, and no new tokens.
        var left = Assert.Single(await FamiliesAsync());
        Assert.Equal(family.Id, left.Id);
        Assert.Equal(family.SecurityStamp, left.SecurityStamp);
        Assert.NotEqual((await StoredAsync(id)).SecurityStamp, left.SecurityStamp);
        Assert.Equal(cookies, _cookies[JwtDefaults.AccessTokenCookie]);
        Assert.False(await IsSignedInAsync());
    }

    [Fact]
    public async Task A_request_whose_sign_in_was_revoked_begins_no_new_one()
    {
        // The former fallback: a family that could not be bound again was replaced by a new one.
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync());

        await ContinueAsync(id, (_, _) => _services.GetRequiredService<RefreshTokenStore>().RevokeAsync(family.Id));

        Assert.Empty(await FamiliesAsync());
        Assert.False(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(OwnChange.Email, Change.SessionsEnded, false)]
    [InlineData(OwnChange.Email, Change.SessionsEnded, true)]
    [InlineData(OwnChange.Email, Change.PasswordReset, false)]
    [InlineData(OwnChange.Email, Change.Blocked, false)]
    [InlineData(OwnChange.TaxNumber, Change.SessionsEnded, false)]
    [InlineData(OwnChange.TaxNumber, Change.SessionsEnded, true)]
    [InlineData(OwnChange.Password, Change.SessionsEnded, false)]
    [InlineData(OwnChange.Password, Change.SessionsEnded, true)]
    [InlineData(OwnChange.Password, Change.Blocked, false)]
    [InlineData(OwnChange.RecoveryCodes, Change.SessionsEnded, false)]
    [InlineData(OwnChange.RecoveryCodes, Change.SessionsEnded, true)]
    [InlineData(OwnChange.Authenticator, Change.SessionsEnded, false)]
    [InlineData(OwnChange.Authenticator, Change.SessionsEnded, true)]
    [InlineData(OwnChange.OtherSessions, Change.SessionsEnded, false)]
    [InlineData(OwnChange.OtherSessions, Change.SessionsEnded, true)]
    [InlineData(OwnChange.ConfirmationCode, Change.SessionsEnded, false)]
    public async Task A_request_whose_sign_in_was_ended_meanwhile_changes_nothing_of_the_account(OwnChange own, Change change, bool duringTheSave)
    {
        // Review R1-A02: the request was authenticated before the administrator's change; its save lost the race (or read the
        // account after it), read the account again and wrote the new address, password or codes over the ended sign-in.
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        _clock.Advance(Totp.Step);
        var tokens = await TokensAsync(id);
        User? left = null;

        await Assert.ThrowsAsync<SignInEndedException>(() => ContinueAsync(
            id,
            async (identity, user) =>
            {
                if (duringTheSave)
                {
                    _hook.Around(1, after: false, EndAsync);
                }
                else
                {
                    await EndAsync();
                }

                await ApplyAsync(own, identity, user, Code(secret));
            }));

        Assert.NotNull(left);
        var stored = await StoredAsync(id);
        Assert.Equal(
            (left.Email, left.TaxNumber, left.PasswordHash, left.SecurityStamp, left.TwoFactorEnabled, 0),
            (stored.Email, stored.TaxNumber, stored.PasswordHash, stored.SecurityStamp, stored.TwoFactorEnabled, stored.AccessFailedCount));
        Assert.Equal(tokens, await TokensAsync(id));
        Assert.False(await IsSignedInAsync());

        async Task EndAsync()
        {
            await ChangeAsync(id, change);
            left = await StoredAsync(id);
        }
    }

    [Fact]
    public async Task A_request_whose_browser_signed_out_meanwhile_changes_nothing_either()
    {
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync());

        await Assert.ThrowsAsync<SignInEndedException>(() => ContinueAsync(
            id,
            async (identity, user) =>
            {
                await _services.GetRequiredService<RefreshTokenStore>().RevokeAsync(family.Id);
                await ApplyAsync(OwnChange.Email, identity, user, string.Empty);
            }));

        Assert.Equal("person@example.com", (await StoredAsync(id)).Email);
    }

    [Theory]
    [InlineData(OwnChange.Email)]
    [InlineData(OwnChange.TaxNumber)]
    [InlineData(OwnChange.Password)]
    [InlineData(OwnChange.RecoveryCodes)]
    [InlineData(OwnChange.OtherSessions)]
    public async Task A_change_that_met_a_harmless_parallel_one_is_made_again_while_the_sign_in_stands(OwnChange own)
    {
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var (before, tokens) = (await StoredAsync(id), await TokensAsync(id));
        _hook.Around(1, after: false, () => RenameElsewhereAsync(id));

        await ContinueAsync(id, (identity, user) => ApplyAsync(own, identity, user, string.Empty));

        Assert.True(_hook.Ran);
        var stored = await StoredAsync(id);
        Assert.Equal("Паралельна", stored.LastName);
        Assert.True(own switch
        {
            OwnChange.Email => stored.Email == "moved@example.com",
            OwnChange.TaxNumber => stored.TaxNumber == "1234567899",
            OwnChange.Password => stored.PasswordHash != before.PasswordHash,
            OwnChange.RecoveryCodes => !tokens.SequenceEqual(await TokensAsync(id)),
            _ => stored.SecurityStamp != before.SecurityStamp,
        });
        Assert.Equal(stored.SecurityStamp, Assert.Single(await FamiliesAsync()).SecurityStamp);
        Assert.True(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(OwnChange.OtherSessions, OwnChange.Password, true)]
    [InlineData(OwnChange.OtherSessions, OwnChange.Password, false)]
    [InlineData(OwnChange.Password, OwnChange.OtherSessions, true)]
    [InlineData(OwnChange.Password, OwnChange.OtherSessions, false)]
    [InlineData(OwnChange.OtherSessions, OwnChange.OtherSessions, true)]
    [InlineData(OwnChange.OtherSessions, OwnChange.OtherSessions, false)]
    public async Task Two_changes_of_the_stamp_at_once_keep_the_browser_signed_in(OwnChange own, OwnChange other, bool otherFirst)
    {
        // Review R1-A03: both requests were authenticated under one stamp. The second change stood on the stamp of the first,
        // which it had not been authenticated under, and the first could no longer bind the family: neither went on.
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync());

        await ContinueAsync(
            id,
            async (identity, user) =>
            {
                if (otherFirst)
                {
                    await InParallelAsync(() => ContinueAsync(id, (theirs, account) => ApplyAsync(other, theirs, account, string.Empty)));
                }

                await ApplyAsync(own, identity, user, string.Empty);
                if (!otherFirst)
                {
                    await InParallelAsync(() => ContinueAsync(id, (theirs, account) => ApplyAsync(other, theirs, account, string.Empty)));
                }
            });

        var current = Assert.Single(await FamiliesAsync());
        Assert.Equal(family.Id, current.Id);
        Assert.NotEqual(family.SecurityStamp, current.SecurityStamp);
        Assert.Equal((await StoredAsync(id)).SecurityStamp, current.SecurityStamp);
        Assert.True(await IsSignedInAsync());

        // An administrator still ends it.
        await ChangeAsync(id, Change.SessionsEnded);
        Assert.False(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_renewal_goes_on_after_an_own_change_under_way_but_not_after_an_administrators(bool own)
    {
        // Review R1-A03: the token was rotated under the former stamp, and the account read after it has a new one. The
        // person's own change bound the family to it in the same transaction, an administrator's binds none.
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        var family = Assert.Single(await FamiliesAsync());
        _clock.Advance(TimeSpan.FromMinutes(10));
        _hook.AroundRotation(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(Token);
            await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(static s => s.SetProperty(static u => u.SecurityStamp, "NEW"), Token);
            if (own)
            {
                await db.RefreshTokenFamilies.Where(f => f.Id == family.Id).ExecuteUpdateAsync(static s => s.SetProperty(static f => f.SecurityStamp, "NEW"), Token);
            }

            await transaction.CommitAsync(Token);
        });

        var signedIn = await IsSignedInAsync();

        Assert.True(_hook.Ran);
        Assert.Equal(own, signedIn);
        Assert.Equal(own ? 1 : 0, (await FamiliesAsync()).Count);
        Assert.Equal(own, await IsSignedInAsync());
    }

    [Fact]
    public async Task A_renewed_sign_in_reaches_the_browser_in_the_answer_of_an_exception_too()
    {
        // JWT-05: the exception handler clears the headers; the browser kept the rotated refresh token and its next request
        // ended the sign-in as a reuse.
        await SignedInAsync();
        var before = _cookies[JwtDefaults.RefreshTokenCookie];
        _clock.Advance(TimeSpan.FromMinutes(6));

        var control = await RequestAsync("GET", static async services =>
        {
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            Assert.True((await context.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded);
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return context;
        });

        Assert.Equal("no-store", control.Response.Headers.CacheControl.ToString());
        Assert.NotEqual(before, _cookies[JwtDefaults.RefreshTokenCookie]);
        _clock.Advance(TimeSpan.FromMinutes(6));
        Assert.True(await IsSignedInAsync());
    }

    [Fact]
    public async Task A_request_in_the_last_second_of_a_sign_in_is_refused_like_one_after_its_end()
    {
        // Review R1-C03: the times of a token are whole seconds, so no access token fits in what is left; the request was
        // answered 500.
        await SignedInAsync();
        await EndInAsync(TimeSpan.FromHours(1) + TimeSpan.FromMilliseconds(500));
        _clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromMilliseconds(200));

        var answer = await RequestAsync("GET", static async services =>
        {
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            Assert.False((await context.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded);
            await context.ChallengeAsync(JwtDefaults.AuthenticationScheme);
            return context.Response;
        });

        Assert.Equal(StatusCodes.Status401Unauthorized, answer.StatusCode);
        Assert.Equal(ClearSiteData.Value, answer.Headers[ClearSiteData.Header].ToString());
        Assert.False(_cookies.ContainsKey(JwtDefaults.RefreshTokenCookie));
        Assert.Empty(await FamiliesAsync());
    }

    [Fact]
    public async Task A_change_in_the_last_second_of_a_sign_in_is_kept_and_continues_nothing()
    {
        // Its access token is still good, so the request is let in; only the new tokens do not fit (review R1-C03).
        var id = await SignedInAsync();
        await EndInAsync(TimeSpan.FromMinutes(2) + TimeSpan.FromMilliseconds(500));
        _clock.Advance(TimeSpan.FromMinutes(2) + TimeSpan.FromMilliseconds(200));
        var before = new Dictionary<string, string>(_cookies);
        var stamp = (await StoredAsync(id)).SecurityStamp;

        await ContinueAsync(id, static (identity, user) => identity.EndOtherSessionsAsync(user));

        Assert.NotEqual(stamp, (await StoredAsync(id)).SecurityStamp);
        Assert.Equal(before, _cookies);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(await IsSignedInAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_sign_in_that_ends_in_the_request_that_renewed_it_gets_no_new_cookies(bool signsOut)
    {
        var id = await SignedInAsync();
        var before = _cookies[JwtDefaults.RefreshTokenCookie];
        _clock.Advance(TimeSpan.FromMinutes(6));

        await RequestAsync("POST", async services =>
        {
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            Assert.True((await context.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded);
            if (signsOut)
            {
                await context.SignOutAsync(JwtDefaults.AuthenticationScheme);
            }
            else
            {
                await ChangeAsync(id, Change.SessionsEnded);
            }

            return true;
        });

        Assert.Equal(signsOut ? null : before, _cookies.GetValueOrDefault(JwtDefaults.RefreshTokenCookie));
        Assert.False(await IsSignedInAsync());
    }

    [Fact]
    public async Task A_request_that_renews_and_continues_its_sign_in_hands_out_the_rotated_token()
    {
        // The continuation issues no refresh token of its own: the one rotated when the request came must not be lost.
        var id = await SignedInAsync();
        var before = _cookies[JwtDefaults.RefreshTokenCookie];
        _clock.Advance(TimeSpan.FromMinutes(6));

        await ContinueAsync(id, static (identity, user) => identity.EndOtherSessionsAsync(user));

        Assert.NotEqual(before, _cookies[JwtDefaults.RefreshTokenCookie]);
        _clock.Advance(TimeSpan.FromMinutes(6));
        Assert.True(await IsSignedInAsync());
    }

    [Fact]
    public async Task A_sign_in_that_renews_only_with_its_device_is_not_prolonged_by_a_change_of_its_own()
    {
        // Else a stolen access cookie would renew itself by a change of the language every few minutes.
        using var device = new SoftwareDevice();
        var id = await SignedInAsync();
        await BindAsync(device);

        var ends = AccessTokenEnd();
        _clock.Advance(TimeSpan.FromMinutes(4));
        await ContinueAsync(id, static (identity, user) => identity.EndOtherSessionsAsync(user));
        Assert.Equal(ends, AccessTokenEnd());
        Assert.True(await IsSignedInAsync());

        // Its token is over: the refresh cookie alone lets nobody in, and the sign-in stands with its cookies.
        _clock.Advance(TimeSpan.FromMinutes(2));
        var before = new Dictionary<string, string>(_cookies);
        var generation = Assert.Single(await FamiliesAsync()).Generation;
        Assert.False(await IsSignedInAsync());
        Assert.False(await IsSignedInAsync("GET"));
        Assert.Equal(before, _cookies);
        Assert.Equal(generation, Assert.Single(await FamiliesAsync()).Generation);
    }

    [Fact]
    public async Task A_read_is_refused_as_soon_as_an_administrator_ended_the_sign_in()
    {
        // The accepted risk of the audit: a read went on for the five minutes of the access token.
        var id = await SignedInAsync();
        Assert.True(await IsSignedInAsync("GET"));

        await ChangeAsync(id, Change.SessionsEnded);

        Assert.False(await IsSignedInAsync("GET"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task The_request_knows_its_person_whom_the_token_does_not_name(int minutesLater)
    {
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(minutesLater));

        var principal = await RequestAsync("GET", static async services =>
            (await services.GetRequiredService<IHttpContextAccessor>().HttpContext!.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Principal!);

        Assert.Equal(("Тест Особа", "person@example.com"), (principal.FindFirst(AppClaimTypes.FullName)?.Value, principal.FindFirst(AppClaimTypes.Email)?.Value));
        Assert.All(principal.Claims, claim => Assert.Equal(principal.FindFirst(AppClaimTypes.Subject)!.Issuer, claim.Issuer));
        Assert.DoesNotContain(
            new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(_services.GetRequiredService<TokenCookies>().Unprotect(JwtDefaults.AccessTokenCookie, _cookies[JwtDefaults.AccessTokenCookie])!).Claims,
            static claim => claim.Value.Contains("person@example.com", StringComparison.Ordinal) || claim.Value.Contains("Особа", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_cookies_name_nobody_and_a_tampered_one_counts_as_none()
    {
        await SignedInAsync();
        var handler = new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler();
        Assert.All(_cookies.Values, value => Assert.False(handler.CanReadToken(value)));

        // The value of one cookie is worth nothing in the other either.
        var (access, refresh) = (_cookies[JwtDefaults.AccessTokenCookie], _cookies[JwtDefaults.RefreshTokenCookie]);
        (_cookies[JwtDefaults.AccessTokenCookie], _cookies[JwtDefaults.RefreshTokenCookie]) = (refresh, access);
        Assert.False(await IsSignedInAsync());

        // Another character within the value: the renewal goes on with the other cookie, then nothing is left to go on with.
        (_cookies[JwtDefaults.AccessTokenCookie], _cookies[JwtDefaults.RefreshTokenCookie]) = (Tampered(access), refresh);
        Assert.True(await IsSignedInAsync());
        _cookies[JwtDefaults.AccessTokenCookie] = Tampered(_cookies[JwtDefaults.AccessTokenCookie]);
        _cookies[JwtDefaults.RefreshTokenCookie] = Tampered(_cookies[JwtDefaults.RefreshTokenCookie]);
        Assert.False(await IsSignedInAsync());
        Assert.Single(await FamiliesAsync());

        static string Tampered(string value)
        {
            var middle = value.Length / 2;
            return string.Concat(value.AsSpan(0, middle), value[middle] == 'A' ? "B" : "A", value.AsSpan(middle + 1));
        }
    }

    [Fact]
    public async Task An_address_nothing_answers_at_reads_and_renews_no_sign_in()
    {
        // Review PIPE-03: GET /x.png rotated the refresh token and read the permissions of every organization.
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(6));
        var (before, family) = (new Dictionary<string, string>(_cookies), Assert.Single(await FamiliesAsync()));

        var signedIn = await RequestAsync("GET", static async services =>
        {
            var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
            context.SetEndpoint(null);
            return (await context.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded;
        });

        Assert.False(signedIn);
        Assert.Equal(before, _cookies);
        Assert.Equal(family.Generation, Assert.Single(await FamiliesAsync()).Generation);
    }

    [Fact]
    public async Task A_copied_refresh_token_is_audited_and_told_to_the_owner()
    {
        await SignedInAsync();
        var copied = new Dictionary<string, string>(_cookies);
        _clock.Advance(TimeSpan.FromMinutes(6));
        Assert.True(await IsSignedInAsync("GET"));

        // The thief's browser, seconds after the owner's: served (a phone changes its network too), but not in silence.
        Swap(copied);
        Assert.True(await IsSignedInAsync("GET", "thief"));
        Assert.Equal([AuditActions.SessionAnomaly], _audit.Actions().Where(static a => a is AuditActions.SessionAnomaly or AuditActions.SessionRevoked));
        Assert.Equal(1, await EmailsAsync());

        // Later: the sign-in ends for both.
        Swap(copied);
        _clock.Advance(TimeSpan.FromMinutes(6));
        Assert.False(await IsSignedInAsync("GET", "thief"));
        Assert.Contains(AuditActions.SessionRevoked, _audit.Actions());
        Assert.Equal(2, await EmailsAsync());
        Assert.Empty(await FamiliesAsync());

        void Swap(Dictionary<string, string> cookies)
        {
            _cookies.Clear();
            foreach (var (name, value) in cookies)
            {
                _cookies[name] = value;
            }
        }
    }

    [Fact]
    public async Task Review13_R1_a_stolen_cookie_of_a_bound_sign_in_is_audited_and_told_to_the_owner_once()
    {
        // R1-D06: it opened nothing, and nobody learned that somebody has it.
        using var device = new SoftwareDevice();
        await SignedInAsync();
        await BindAsync(device);
        _clock.Advance(TimeSpan.FromMinutes(6));
        var kept = new Dictionary<string, string>(_cookies);

        // The browser itself without its key yet: refused as before, and no alarm.
        Assert.False(await IsSignedInAsync("GET"));
        Assert.DoesNotContain(AuditActions.SessionAnomaly, _audit.Actions());
        Assert.Equal(0, await EmailsAsync());

        Assert.False(await IsSignedInAsync("GET", "thief"));
        Assert.False(await IsSignedInAsync("POST", "thief"));

        Assert.Single(_audit.Actions(), static action => action == AuditActions.SessionAnomaly);
        Assert.DoesNotContain(AuditActions.SessionRevoked, _audit.Actions());
        Assert.Equal("Підозріле використання Вашого сеансу в КОД", Assert.Single(await MailsAsync()).Subject);
        Assert.Equal(kept, _cookies);
        Assert.Single(await FamiliesAsync());
    }

    [Fact]
    public async Task Review13_R1_hardware_that_signs_late_ends_no_sign_in()
    {
        // R1-D01: the token was rotated before the hardware signed, and the reuse interval ran out while it did not answer.
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        UseHardwareKey(store);
        await SignedInAsync();
        _clock.Advance(TimeSpan.FromMinutes(6));

        using var taken = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var held = Task.Run(
            () => JwtHardwareLane.Run(() =>
            {
                taken.Set();
                release.Wait(Token);
                return 0;
            }),
            Token);
        taken.Wait(Token);
        Task<bool>? first = null;
        try
        {
            first = Task.Run(() => TryAsync(), Token);

            // As long as a rotation saved before the signature would need to show (it is not saved any more).
            for (var i = 0; i < 40 && Assert.Single(await FamiliesAsync()).Generation == 0; i++)
            {
                await Task.Delay(50, Token);
            }

            // The page is loaded again before the first answer came: the browser still has the former token.
            _clock.Advance(TimeSpan.FromSeconds(11));
            Assert.False(await TryAsync());
        }
        finally
        {
            release.Set();
            await held;
            if (first is not null)
            {
                Assert.False(await first);
            }
        }

        // Nothing was rotated without a signature, so the token of the browser is still the current one.
        Assert.Equal(0, Assert.Single(await FamiliesAsync()).Generation);
        Assert.True(await IsSignedInAsync("GET"));
        Assert.Equal(1, Assert.Single(await FamiliesAsync()).Generation);
        Assert.DoesNotContain(AuditActions.SessionRevoked, _audit.Actions());

        async Task<bool> TryAsync()
        {
            try
            {
                return await IsSignedInAsync("GET");
            }
            catch (SigningKeyUnavailableException)
            {
                return false;
            }
        }
    }

    [Fact]
    public async Task Review13_R1_a_right_password_whose_token_was_not_signed_is_no_failure()
    {
        // R1-D02: the reservation of the right password was never taken back.
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        UseHardwareKey(store);
        var (id, _, _) = await EnrolledAsync();
        var stored = await StoredAsync(id);
        Assert.True(_services.GetRequiredService<JwtSigningKey>().CanSign());

        await WhileTheKeyIsSilentAsync(async () => await Assert.ThrowsAsync<SigningKeyUnavailableException>(() => SignInAsync(stored.Email, Password)));

        var key = SignInGuardStore.AddressKey(stored.NormalizedEmail);
        await using var scope = _services.CreateAsyncScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>()
            .Where(g => g.Key == key).Select(static g => g.Failures).FirstOrDefaultAsync(Token));
    }

    [Fact]
    public async Task Review13_R1_a_wrong_password_stays_counted_while_the_key_is_silent()
    {
        // The other side of R1-D02: only a right password comes as far as the key, so a guess is counted as ever.
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        UseHardwareKey(store);
        var (id, _, _) = await EnrolledAsync();
        var stored = await StoredAsync(id);
        Assert.True(_services.GetRequiredService<JwtSigningKey>().CanSign());

        await WhileTheKeyIsSilentAsync(async () => Assert.False((await SignInAsync(stored.Email, "A-Wrong-Password-11")).IsSuccess));

        var key = SignInGuardStore.AddressKey(stored.NormalizedEmail);
        await using var scope = _services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<SignInGuard>()
            .Where(g => g.Key == key).Select(static g => g.Failures).FirstOrDefaultAsync(Token));
    }

    [Fact]
    public async Task Review13_R1_a_change_whose_tokens_were_not_signed_is_answered_and_keeps_the_browser_signed_in()
    {
        // R1-D02: the new password was saved and the request answered 503, as if it were not.
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        UseHardwareKey(store);
        var id = await SignedInAsync();
        var before = (await StoredAsync(id)).PasswordHash;

        await WhileTheKeyIsSilentAsync(() => ContinueAsync(id, static (identity, user) => identity.ChangePasswordAsync(user, Password, "Another-Strong-Pass-77")));

        // The change is saved and the sign-in bound to it; only the access token that does not know of it is gone.
        var stored = await StoredAsync(id);
        Assert.NotEqual(before, stored.PasswordHash);
        Assert.DoesNotContain(JwtDefaults.AccessTokenCookie, _cookies.Keys);
        Assert.Contains(JwtDefaults.RefreshTokenCookie, _cookies.Keys);
        Assert.Equal(stored.SecurityStamp, Assert.Single(await FamiliesAsync()).SecurityStamp);

        // The next request has a token issued.
        Assert.True(await IsSignedInAsync());
        Assert.Contains(JwtDefaults.AccessTokenCookie, _cookies.Keys);
    }

    [Fact]
    public async Task Review13_R1_an_enrolment_whose_session_was_not_signed_still_hands_out_the_recovery_codes()
    {
        // R1-D02: the authenticator was connected and its codes saved, and the 503 lost the only answer that shows them.
        SoftwareKeyStore.SkipWithoutSupport();
        using var store = new SoftwareKeyStore();
        UseHardwareKey(store);
        var id = await CreateAsync();
        await EnterPasswordAsync(id);
        var draft = await DraftAsync();
        Result<ODC.Modules.Identity.Auth.Dtos.RecoveryCodesResponseDto>? result = null;

        await WhileTheKeyIsSilentAsync(async () => result = await EnrollAsync(draft));

        Assert.Equal(10, result!.Ok().Codes.Count);
        Assert.True((await StoredAsync(id)).TwoFactorEnabled);

        // No session began, so none is recorded: the person signs in with the password and the new authenticator.
        Assert.Empty(await FamiliesAsync());
        Assert.Equal([AuditActions.AuthenticatorEnrolled], _audit.Actions());
        Assert.False(await IsSignedInAsync());
    }

    /// <summary>
    /// Runs requests while the hardware of the signing key answers nobody: another signature holds it until they are done.
    /// </summary>
    /// <param name="requests">The requests.</param>
    /// <returns>A task that completes when the device is given back.</returns>
    private static async Task WhileTheKeyIsSilentAsync(Func<Task> requests)
    {
        using var taken = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var held = Task.Run(
            () => JwtHardwareLane.Run(() =>
            {
                taken.Set();
                release.Wait(Token);
                return 0;
            }),
            Token);
        taken.Wait(Token);
        try
        {
            await requests();
        }
        finally
        {
            release.Set();
            await held;
        }
    }

    /// <summary>
    /// The code an e-mail carries: its six digits.
    /// </summary>
    /// <param name="mail">The e-mail.</param>
    /// <returns>The code.</returns>
    private static string CodeIn(EmailMessage mail) => Regex.Match(mail.Text, @"\b\d{6}\b").Value;

    /// <summary>
    /// Makes a change of the person's own account.
    /// </summary>
    /// <param name="own">The change.</param>
    /// <param name="identity">The identity service of the request.</param>
    /// <param name="user">The account as the request read it.</param>
    /// <param name="code">The current code of the authenticator.</param>
    /// <returns>A task.</returns>
    private static async Task ApplyAsync(OwnChange own, IIdentityService identity, User user, string code)
    {
        switch (own)
        {
            case OwnChange.Email:
                Assert.True((await identity.UpdateAsync(user, () =>
                {
                    user.ChangeEmail("moved@example.com");
                    return Task.FromResult(Result.Success());
                })).IsSuccess);
                break;
            case OwnChange.TaxNumber:
                Assert.True((await identity.UpdateAsync(user, () =>
                {
                    user.SetTaxNumber("1234567899");
                    return Task.FromResult(Result.Success());
                })).IsSuccess);
                break;
            case OwnChange.Password:
                Assert.True((await identity.ChangePasswordAsync(user, Password, "Another-Strong-Pass-77")).IsSuccess);
                break;
            case OwnChange.RecoveryCodes:
                Assert.Equal(10, (await identity.GenerateRecoveryCodesAsync(user)).Count);
                break;
            case OwnChange.Authenticator:
                Assert.True((await identity.ResetAuthenticatorAsync(user)).IsSuccess);
                break;
            case OwnChange.ConfirmationCode:
                Assert.True(await identity.VerifyAuthenticatorCodeAsync(user, code));
                break;
            default:
                await identity.EndOtherSessionsAsync(user);
                break;
        }
    }

    /// <summary>
    /// Runs another request of the browser while one is under way: in an execution context of its own, because the accessor
    /// of the HTTP context takes the context of the request it was set in away when another one is set in the same flow.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>A task.</returns>
    private static async Task InParallelAsync(Func<Task> request)
    {
        Task running;
        using (ExecutionContext.SuppressFlow())
        {
            running = Task.Run(request, CancellationToken.None);
        }

        await running;
    }

    /// <summary>
    /// Has the tokens signed by a key opened like one in hardware. Called before anything asks for the signing key, which
    /// reads the settings once.
    /// </summary>
    /// <param name="store">The store that keeps the key.</param>
    private void UseHardwareKey(SoftwareKeyStore store)
        => _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<JwtOptions>>().Value.HardwareKey = store.Create("P-256");

    /// <summary>
    /// Decodes an authenticator key and computes its code of now.
    /// </summary>
    /// <param name="secret">The secret.</param>
    /// <returns>The six digits.</returns>
    private string Code(byte[] secret) => Totp.Compute(secret, Totp.TimeStep(_clock.GetUtcNow())).ToString("D6", CultureInfo.InvariantCulture);

    /// <summary>
    /// Sends a request of the person's browser: a scope and an HTTP context of its own, the browser's cookies, and what the
    /// response sets kept for the next one.
    /// </summary>
    /// <typeparam name="T">The type of what the request gives.</typeparam>
    /// <param name="method">The HTTP method.</param>
    /// <param name="work">The request's work.</param>
    /// <param name="userAgent">The browser's name.</param>
    /// <returns>The result.</returns>
    private async Task<T> RequestAsync<T>(string method, Func<IServiceProvider, Task<T>> work, string userAgent = "browser")
    {
        await using var scope = _services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var response = new StartingResponse();
        context.Features.Set<IHttpResponseFeature>(response);
        context.Request.Method = method;
        context.SetEndpoint(new Endpoint(null, EndpointMetadataCollection.Empty, "tests"));
        context.Connection.RemoteIpAddress = _address is null ? null : IPAddress.Parse(_address);
        context.Request.Headers.UserAgent = userAgent;
        context.Request.Headers.Cookie = string.Join("; ", _cookies.Select(static c => $"{c.Key}={c.Value}"));
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        var result = await work(scope.ServiceProvider);
        await response.StartAsync();
        foreach (var cookie in SetCookieHeaderValue.ParseList([.. context.Response.Headers.SetCookie.OfType<string>()]))
        {
            if (cookie.Value.Length == 0)
            {
                _cookies.Remove(cookie.Name.ToString());
            }
            else
            {
                _cookies[cookie.Name.ToString()] = cookie.Value.ToString();
            }
        }

        return result;
    }

    /// <summary>
    /// Enters the right password: the browser holds the pending sign-in.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private Task<bool> EnterPasswordAsync(Guid id) => RequestAsync("POST", async services =>
    {
        var user = (await services.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        Assert.True((await services.GetRequiredService<SignInManager<User>>().PasswordSignInAsync(user, Password, isPersistent: false, lockoutOnFailure: false)).RequiresTwoFactor);
        return true;
    });

    /// <summary>
    /// Sends the first step of a sign-in, the address with the password.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="password">The password.</param>
    /// <param name="cancellationToken">The request's token, the test's by default.</param>
    /// <returns>The result.</returns>
    private Task<Result<ODC.Modules.Identity.Auth.Dtos.LoginResponseDto>> SignInAsync(string? email, string password, CancellationToken? cancellationToken = null)
        => RequestAsync("POST", services => services.GetRequiredService<SignInHandler>().HandleAsync(new SignInCommand(email, password, false), cancellationToken ?? Token));

    /// <summary>
    /// Sends a request whose client is gone at the latest as the handler writes its audit entry, with the cabinet's own audit
    /// logger: the handler's token and the request's are cancelled together, as a server does.
    /// </summary>
    /// <typeparam name="THandler">The type of the handler.</typeparam>
    /// <typeparam name="TResult">The type of its answer.</typeparam>
    /// <param name="client">Cancelled as the client hangs up.</param>
    /// <param name="attempt">Calls the handler.</param>
    /// <returns>The answer nobody waits for.</returns>
    private Task<TResult> HangUpAsync<THandler, TResult>(CancellationTokenSource client, Func<THandler, CancellationToken, Task<TResult>> attempt)
        => RequestAsync("POST", services =>
        {
            services.GetRequiredService<IHttpContextAccessor>().HttpContext!.RequestAborted = client.Token;
            var logger = new AuditLogger(services.GetRequiredService<MasterDbContext>(), new PendingAudit(), services.GetRequiredService<ICurrentUser>(), _clock);
            return attempt(ActivatorUtilities.CreateInstance<THandler>(services, new HangingUpAudit(logger, client)), client.Token);
        });

    /// <summary>
    /// Reads the audit trail of the master database.
    /// </summary>
    /// <returns>The entries, oldest first.</returns>
    private async Task<List<AuditEntry>> TrailAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking().OrderBy(static e => e.Id).ToListAsync(Token);
    }

    /// <summary>
    /// Enters the code of the authenticator.
    /// </summary>
    /// <param name="secret">The authenticator's secret.</param>
    /// <returns>The result.</returns>
    private Task<Result> CompleteAsync(byte[] secret)
        => RequestAsync("POST", services => services.GetRequiredService<CompleteSignInWithAuthenticatorHandler>().HandleAsync(new CompleteSignInWithAuthenticatorCommand(Code(secret), false), Token));

    /// <summary>
    /// Enters a recovery code.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The result.</returns>
    private Task<Result> CompleteWithRecoveryCodeAsync(string code)
        => RequestAsync("POST", services => services.GetRequiredService<CompleteSignInWithRecoveryCodeHandler>().HandleAsync(new CompleteSignInWithRecoveryCodeCommand(code), Token));

    /// <summary>
    /// Opens the setup page: the pending sign-in carries a key of its own.
    /// </summary>
    /// <returns>The key.</returns>
    private async Task<string> DraftAsync()
        => (await RequestAsync("GET", static services => services.GetRequiredService<SignInFlow>().GetAuthenticatorDraftAsync()))!;

    /// <summary>
    /// Enters the first code of the key being enrolled.
    /// </summary>
    /// <param name="key">The key of the setup page.</param>
    /// <returns>The recovery codes, or an error.</returns>
    private Task<Result<ODC.Modules.Identity.Auth.Dtos.RecoveryCodesResponseDto>> EnrollAsync(string key) => EnrollAsync(key, Totp.DecodeBase32(key)!);

    /// <summary>
    /// Enters the code of some secret as the first code of the key being enrolled.
    /// </summary>
    /// <param name="key">The key of the setup page.</param>
    /// <param name="secret">The secret the code is computed with: another than the key's gives a wrong code.</param>
    /// <returns>The recovery codes, or an error.</returns>
    private Task<Result<ODC.Modules.Identity.Auth.Dtos.RecoveryCodesResponseDto>> EnrollAsync(string key, byte[] secret)
    {
        Assert.NotEmpty(key);
        return RequestAsync("POST", services => services.GetRequiredService<EnrollAuthenticatorHandler>().HandleAsync(new EnrollAuthenticatorCommand(Code(secret), false), Token));
    }

    /// <summary>
    /// Asks for the key of the setup page.
    /// </summary>
    /// <returns>The key, or an error.</returns>
    private Task<Result<ODC.Modules.Identity.Auth.Dtos.AuthenticatorSetupResponseDto>> SetupAsync()
        => RequestAsync("GET", static services => services.GetRequiredService<GetAuthenticatorKeyHandler>().HandleAsync(new GetAuthenticatorKeyQuery(), Token));

    /// <summary>
    /// Asks for the e-mailed code an enrolment after a reset needs.
    /// </summary>
    /// <param name="previous">The token of the previous request.</param>
    /// <returns>The token, or an error.</returns>
    private Task<Result<AuthenticatorCodeSentDto>> SendCodeAsync(string? previous = null)
        => RequestAsync("POST", services => services.GetRequiredService<SendAuthenticatorCodeHandler>().HandleAsync(new SendAuthenticatorCodeCommand(previous), Token));

    /// <summary>
    /// Enters the e-mailed code.
    /// </summary>
    /// <param name="token">The token of the request.</param>
    /// <param name="code">The code.</param>
    /// <returns>The result.</returns>
    private Task<Result> ConfirmCodeAsync(string token, string code)
        => RequestAsync("POST", services => services.GetRequiredService<ConfirmAuthenticatorCodeHandler>().HandleAsync(new ConfirmAuthenticatorCodeCommand(token, code), Token));

    /// <summary>
    /// Enters wrong e-mailed codes, each of them counted.
    /// </summary>
    /// <param name="token">The token of the request.</param>
    /// <param name="count">How many.</param>
    /// <returns>A task.</returns>
    private async Task WrongCodesAsync(string token, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Assert.Equal(EmailCodeRefusal.WrongCode, (await ConfirmCodeAsync(token, "x")).Error?.Code);
        }
    }

    /// <summary>
    /// Resets the authenticator in a request of an administrator.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>A task.</returns>
    private async Task ResetAuthenticatorAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        Assert.True((await scope.ServiceProvider.GetRequiredService<IIdentityService>().ResetAuthenticatorAsync(user)).IsSuccess);
    }

    /// <summary>
    /// Sends a changing request of the signed-in browser that re-issues its tokens at the end, as the profile's do.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="change">What the request does after it was authenticated and read the account.</param>
    /// <returns>Always <see langword="true"/>.</returns>
    private Task<bool> ContinueAsync(Guid id, Func<IIdentityService, User, Task> change) => RequestAsync("POST", async services =>
    {
        var context = services.GetRequiredService<IHttpContextAccessor>().HttpContext!;
        Assert.True((await context.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded);
        var user = (await services.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        await change(services.GetRequiredService<IIdentityService>(), user);
        await services.GetRequiredService<SignInManager<User>>().RefreshSignInAsync(user);
        return true;
    });

    /// <summary>
    /// Whether a request of the browser would be let in.
    /// </summary>
    /// <param name="method">The HTTP method: a changing request by default.</param>
    /// <param name="userAgent">The browser's name.</param>
    /// <returns><see langword="true"/> while the browser is signed in.</returns>
    private Task<bool> IsSignedInAsync(string method = "POST", string userAgent = "browser") => RequestAsync(
        method,
        static async services => (await services.GetRequiredService<IHttpContextAccessor>().HttpContext!.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded,
        userAgent);

    /// <summary>
    /// Has the only sign-in end at a moment, as an activity between two seconds does.
    /// </summary>
    /// <param name="left">The time it has left.</param>
    /// <returns>A task.</returns>
    private async Task EndInAsync(TimeSpan left)
    {
        var end = _clock.GetUtcNow() + left;
        await using var scope = _services.CreateAsyncScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.ExecuteUpdateAsync(s => s.SetProperty(static f => f.ExpiresAt, end), Token));
    }

    /// <summary>
    /// Binds the only sign-in to a device that has renewed it once: nothing but its key renews it from now on.
    /// </summary>
    /// <param name="device">The device.</param>
    /// <returns>A task.</returns>
    private async Task BindAsync(SoftwareDevice device)
    {
        var now = _clock.GetUtcNow();
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.ExecuteUpdateAsync(
            s => s.SetProperty(static f => f.BoundKey, device.PublicKey)
                .SetProperty(static f => f.BoundAlgorithm, DeviceKeyAlgorithm.Es256)
                .SetProperty(static f => f.BoundAt, now)
                .SetProperty(static f => f.BindingConfirmedAt, now),
            Token);
    }

    /// <summary>
    /// When the access token of the browser ends.
    /// </summary>
    /// <returns>The moment.</returns>
    private DateTime AccessTokenEnd()
        => new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(_services.GetRequiredService<TokenCookies>().Unprotect(JwtDefaults.AccessTokenCookie, _cookies[JwtDefaults.AccessTokenCookie])!).ValidTo;

    /// <summary>
    /// Creates an account and signs it in with its authenticator.
    /// </summary>
    /// <returns>The account.</returns>
    private async Task<Guid> SignedInAsync()
    {
        var (id, secret, _) = await EnrolledAsync();
        await EnterPasswordAsync(id);
        Assert.True((await CompleteAsync(secret)).IsSuccess);
        return id;
    }

    /// <summary>
    /// Counts the queued e-mails.
    /// </summary>
    /// <returns>The count.</returns>
    private async Task<int> EmailsAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.CountAsync(Token);
    }

    /// <summary>
    /// Reads the queued e-mails.
    /// </summary>
    /// <returns>The messages.</returns>
    private async Task<List<EmailMessage>> MailsAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.AsNoTracking().ToListAsync(Token);
        return [.. rows.Select(row => _services.GetRequiredService<EmailQueue>().Open(row.Payload))];
    }

    /// <summary>
    /// Changes the account in a request of an administrator.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeAsync(Guid id, Change change)
    {
        await using var scope = _services.CreateAsyncScope();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        switch (change)
        {
            case Change.PasswordReset:
                Assert.True((await identity.RemovePasswordAsync(user)).IsSuccess);
                break;
            case Change.Blocked:
                user.SetActive(false);
                await identity.InvalidateSessionsAsync(user);
                break;
            default:
                await identity.InvalidateSessionsAsync(user);
                break;
        }
    }

    /// <summary>
    /// Changes the person's name in another request, with a new concurrency stamp (a change that ends no sign-in).
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>A task.</returns>
    private async Task RenameElsewhereAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = (await users.FindByIdAsync(id.ToString()))!;
        user.UpdatePersonalData("Паралельна", user.FirstName, user.MiddleName, user.PhoneNumber);
        Assert.True((await users.UpdateAsync(user)).Succeeded);
    }

    /// <summary>
    /// Reads the tokens of an account (the authenticator's key, the used code, the recovery codes) as they are stored.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The names and the encrypted values, in order.</returns>
    private async Task<List<string>> TokensAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        var tokens = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().UserTokens.AsNoTracking().Where(t => t.UserId == id).ToListAsync(Token);
        return [.. tokens.Select(static t => $"{t.Name}={t.Value}").Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Saves a key to the account as another sign-in of it does.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="enable">Whether the other sign-in also finished its enrolment.</param>
    /// <returns>The key.</returns>
    private async Task<string> EnrollElsewhereAsync(Guid id, bool enable)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = (await users.FindByIdAsync(id.ToString()))!;
        var key = users.GenerateNewAuthenticatorKey();
        await ((IUserAuthenticatorKeyStore<User>)scope.ServiceProvider.GetRequiredService<IUserStore<User>>()).SetAuthenticatorKeyAsync(user, key, Token);
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        if (enable)
        {
            Assert.True((await users.SetTwoFactorEnabledAsync(user, true)).Succeeded);
        }

        return key;
    }

    /// <summary>
    /// Creates an account with a password and no authenticator.
    /// </summary>
    /// <returns>The account.</returns>
    private async Task<Guid> CreateAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var user = new User("person@example.com", "Тест", "Особа", null);
        Assert.True((await scope.ServiceProvider.GetRequiredService<UserManager<User>>().CreateAsync(user, Password)).Succeeded);
        return user.Id;
    }

    /// <summary>
    /// Creates an account with a password, an enrolled authenticator and recovery codes.
    /// </summary>
    /// <returns>The account, the authenticator's secret and the codes.</returns>
    private async Task<(Guid Id, byte[] Secret, IReadOnlyList<string> Codes)> EnrolledAsync()
    {
        var id = await CreateAsync();
        var key = await EnrollElsewhereAsync(id, enable: true);
        await using var scope = _services.CreateAsyncScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        return (id, Totp.DecodeBase32(key)!, await scope.ServiceProvider.GetRequiredService<IIdentityService>().GenerateRecoveryCodesAsync(user));
    }

    /// <summary>
    /// Reads the authenticator key of an account.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The key.</returns>
    private async Task<string?> KeyAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        return await users.GetAuthenticatorKeyAsync((await users.FindByIdAsync(id.ToString()))!);
    }

    /// <summary>
    /// Reads an account as the database holds it.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>What is stored.</returns>
    private async Task<User> StoredAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id, Token);
    }

    /// <summary>
    /// Reads the refresh token families.
    /// </summary>
    /// <returns>The families.</returns>
    private async Task<List<RefreshTokenFamily>> FamiliesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.AsNoTracking().ToListAsync(Token);
    }

    /// <summary>
    /// A response that runs what waits for its start, last registered first, like a server's.
    /// </summary>
    private sealed class StartingResponse : HttpResponseFeature
    {
        /// <summary>
        /// What waits for the start.
        /// </summary>
        private readonly Stack<(Func<object, Task> Callback, object State)> _starting = new();

        /// <inheritdoc />
        public override void OnStarting(Func<object, Task> callback, object state) => _starting.Push((callback, state));

        /// <summary>
        /// Starts the response.
        /// </summary>
        /// <returns>A task.</returns>
        public async Task StartAsync()
        {
            while (_starting.TryPop(out var waiting))
            {
                await waiting.Callback(waiting.State);
            }
        }
    }

    /// <summary>
    /// Runs something once right before or right after the n-th save that changes an account (or its tokens).
    /// </summary>
    private sealed class AccountSaveHook : SaveChangesInterceptor
    {
        /// <summary>
        /// What to run, until it ran.
        /// </summary>
        private Func<Task>? _action;

        /// <summary>
        /// The saves of accounts left before the one to act on.
        /// </summary>
        private int _left;

        /// <summary>
        /// Whether to act after the save instead of before it.
        /// </summary>
        private bool _after;

        /// <summary>
        /// Whether a save counts.
        /// </summary>
        private Func<DbContext, bool> _counts = ChangesAccount;

        /// <summary>
        /// Gets a value indicating whether the action ran.
        /// </summary>
        public bool Ran { get; private set; }

        /// <summary>
        /// Sets what to run.
        /// </summary>
        /// <param name="save">The number of the save, from 1.</param>
        /// <param name="after">Whether to run it after the save.</param>
        /// <param name="action">What to run (its own saves are not counted).</param>
        public void Around(int save, bool after, Func<Task> action) => (_left, _after, _action, _counts) = (save, after, action, ChangesAccount);

        /// <summary>
        /// Sets what to run right after the next rotation of a refresh token.
        /// </summary>
        /// <param name="action">What to run.</param>
        public void AroundRotation(Func<Task> action) => (_left, _after, _action, _counts) = (1, true, action, RotatesToken);

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            if (_action is not null && _counts(eventData.Context!) && --_left == 0 && !_after)
            {
                await RunAsync();
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }

        /// <inheritdoc />
        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (_action is not null && _left == 0 && _after)
            {
                await RunAsync();
            }

            return await base.SavedChangesAsync(eventData, result, cancellationToken);
        }

        /// <summary>
        /// Whether a save changes an account or one of its tokens.
        /// </summary>
        /// <param name="context">The context.</param>
        /// <returns><see langword="true"/> when it does.</returns>
        private static bool ChangesAccount(DbContext context)
            => context.ChangeTracker.Entries().Any(static e => e.Entity is User or IdentityUserToken<Guid> && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);

        /// <summary>
        /// Whether a save rotates a refresh token.
        /// </summary>
        /// <param name="context">The context.</param>
        /// <returns><see langword="true"/> when it does.</returns>
        private static bool RotatesToken(DbContext context)
            => context.ChangeTracker.Entries<RefreshTokenFamily>().Any(static e => e.State is EntityState.Modified);

        /// <summary>
        /// Runs the action once.
        /// </summary>
        /// <returns>A task.</returns>
        private async Task RunAsync()
        {
            var action = _action!;
            _action = null;
            Ran = true;
            await action();
        }
    }

    /// <summary>
    /// The cabinet's audit logger of a request whose client hangs up right before an entry is written at once.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="client">The client.</param>
    private sealed class HangingUpAudit(IAuditLogger logger, CancellationTokenSource client) : IAuditLogger
    {
        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
            => logger.Add(action, entityType, entityId, details, trail);

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null) => logger.AddFor(action, userId, userName, details);

        /// <inheritdoc />
        public void Discard() => logger.Discard();

        /// <inheritdoc />
        public async Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            await client.CancelAsync();
            await logger.WriteAsync(action, userId, userName, details, cancellationToken);
        }
    }

    /// <summary>
    /// Identity's password hasher that runs something once as a password is compared.
    /// </summary>
    private sealed class HookedHasher : PasswordHasher<User>
    {
        /// <summary>
        /// Gets or sets what to run, until it ran.
        /// </summary>
        public Action? During { get; set; }

        /// <inheritdoc />
        public override PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword)
        {
            var action = During;
            During = null;
            action?.Invoke();
            return base.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    /// <summary>
    /// Refuses every passkey.
    /// </summary>
    private sealed class RefusingPasskeys : IPasskeyHandler<User>
    {
        /// <summary>
        /// What to run while an answer is checked, in the flow of the test.
        /// </summary>
        public static readonly AsyncLocal<Action?> During = new();

        /// <inheritdoc />
        public Task<PasskeyCreationOptionsResult> MakeCreationOptionsAsync(PasskeyUserEntity userEntity, HttpContext httpContext) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<PasskeyRequestOptionsResult> MakeRequestOptionsAsync(User? user, HttpContext httpContext) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<PasskeyAttestationResult> PerformAttestationAsync(PasskeyAttestationContext context) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<PasskeyAssertionResult<User>> PerformAssertionAsync(PasskeyAssertionContext context)
        {
            During.Value?.Invoke();
            return Task.FromResult(PasskeyAssertionResult.Fail<User>(new PasskeyException("The signature is wrong.")));
        }
    }

    /// <summary>
    /// An account without permissions.
    /// </summary>
    private sealed class NoPermissions : IAccountPermissions
    {
        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }
}
