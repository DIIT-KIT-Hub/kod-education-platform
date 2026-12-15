using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Commands.CompleteSignIn;
using ODC.Modules.Identity.Auth.Commands.EnrollAuthenticator;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Authentication;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Platform.Infrastructure.Identity;

/// <summary>
/// No session outlives an administrator's change (review R1-Z01), on PostgreSQL with the real sign-in manager, both token
/// handlers and the real use cases of the second step: a password reset, an end of all sessions or a block that comes at
/// any moment of a sign-in — before its code is checked, between the check and the session, during the enrolment — or of a
/// request that re-issues the tokens of its browser leaves no session behind, while the request's own changes go on.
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
    /// The cookies of the person's browser.
    /// </summary>
    private readonly Dictionary<string, string> _cookies = [];

    /// <summary>
    /// The services, one scope per request.
    /// </summary>
    private readonly ServiceProvider _services;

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
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton<RefreshTokenStore>();
        services.AddSingleton<TwoFactorRedemptions>();
        services.AddSingleton<SignInGuardStore>();
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<AccountLockout>();
        services.AddScoped<AccountSaves>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        services.AddSingleton<IAccountPermissions>(new NoPermissions());
        services.AddScoped<KnownDevices>();
        services.AddScoped<SignInFlow>();
        services.AddScoped<CompleteSignInWithAuthenticatorHandler>();
        services.AddScoped<CompleteSignInWithRecoveryCodeHandler>();
        services.AddScoped<EnrollAuthenticatorHandler>();
        services.AddSingleton<EmailQueue>();
        services.AddScoped<DeliveredMessage>();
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

    [Theory]
    [InlineData(1, false, false)]
    [InlineData(2, false, false)]
    [InlineData(3, false, false)]
    [InlineData(3, true, true)]
    [InlineData(4, true, true)]
    public async Task An_enrolment_issues_no_session_when_the_sessions_were_ended_at_any_of_its_steps(int save, bool after, bool enabled)
    {
        // The saves of the account: the draft's key, the used code, the second factor, the recovery codes.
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
        // Review R1-Z03: the save of the draft lost the race to the other sign-in's enrolment and was made again on top of it.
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
        _hook.Around(3, after: false, () => EnrollElsewhereAsync(id, enable: false));

        var result = await EnrollAsync(key);

        Assert.True(_hook.Ran);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, result.Error?.Code);
        Assert.False((await StoredAsync(id)).TwoFactorEnabled);
        Assert.Empty(await FamiliesAsync());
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

        await ContinueAsync(id, (_, _) => _services.GetRequiredService<RefreshTokenStore>().RevokeAsync(family.Id, Token));

        Assert.Empty(await FamiliesAsync());
        Assert.False(await IsSignedInAsync());
    }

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
    /// <returns>The result.</returns>
    private async Task<T> RequestAsync<T>(string method, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = method;
        context.Request.Headers.Cookie = string.Join("; ", _cookies.Select(static c => $"{c.Key}={c.Value}"));
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        var result = await work(scope.ServiceProvider);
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
    private Task<Result<ODC.Modules.Identity.Auth.Dtos.RecoveryCodesResponseDto>> EnrollAsync(string key)
        => RequestAsync("POST", services => services.GetRequiredService<EnrollAuthenticatorHandler>().HandleAsync(new EnrollAuthenticatorCommand(Code(Totp.DecodeBase32(key)!), false), Token));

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
    /// Whether a changing request of the browser would be let in.
    /// </summary>
    /// <returns><see langword="true"/> while the browser is signed in.</returns>
    private Task<bool> IsSignedInAsync() => RequestAsync("POST", static async services =>
        (await services.GetRequiredService<IHttpContextAccessor>().HttpContext!.AuthenticateAsync(JwtDefaults.AuthenticationScheme)).Succeeded);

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
        /// Gets a value indicating whether the action ran.
        /// </summary>
        public bool Ran { get; private set; }

        /// <summary>
        /// Sets what to run.
        /// </summary>
        /// <param name="save">The number of the save, from 1.</param>
        /// <param name="after">Whether to run it after the save.</param>
        /// <param name="action">What to run (its own saves are not counted).</param>
        public void Around(int save, bool after, Func<Task> action) => (_left, _after, _action) = (save, after, action);

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(eventData);
            if (_action is not null && ChangesAccount(eventData.Context!) && --_left == 0 && !_after)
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
    /// An account without permissions.
    /// </summary>
    private sealed class NoPermissions : IAccountPermissions
    {
        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>());
    }
}
