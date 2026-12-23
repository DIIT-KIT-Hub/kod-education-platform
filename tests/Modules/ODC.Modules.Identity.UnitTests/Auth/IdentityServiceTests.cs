using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Email;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Passwords;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Identity.TwoFactor;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The identity service on a real <see cref="UserManager{TUser}"/> configured like the cabinet (password rules, lockout,
/// the replay-protected authenticator, encrypted secrets, Ukrainian errors, the breached password check): accounts
/// without passwords, password changes that count wrong guesses, authenticator codes, recovery codes and unlocking.
/// </summary>
public sealed class IdentityServiceTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// A password that satisfies the rules.
    /// </summary>
    private const string Password = "Correct-Horse-Battery-9";

    /// <summary>
    /// The clock of the authenticator codes.
    /// </summary>
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The breached password service.
    /// </summary>
    private readonly PwnedPasswords _pwned = new();

    /// <summary>
    /// The audit entries written by the services.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The scope of the test.
    /// </summary>
    private readonly AsyncServiceScope _scope;

    /// <summary>
    /// Initializes a new instance of the <see cref="IdentityServiceTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public IdentityServiceTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MasterDbContext>(options => database.UseMaster(options));
        services.AddSingleton<ILookupNormalizer, EmailLookupNormalizer>();
        services.Configure<PasswordHasherOptions>(static options => options.IterationCount = CabinetPasswordHasher.Iterations);
        services.AddScoped<IPasswordHasher<User>, CabinetPasswordHasher>();
        services.AddSingleton<CommonPasswords>();
        services.AddSingleton<OrganizationRegistry>();
        services.AddIdentityCore<User>(static options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<Role>()
            .AddEntityFrameworkStores<MasterDbContext>()
            .AddUserManager<CabinetUserManager>()
            .AddUserStore<ProtectedUserStore>()
            .AddErrorDescriber<UkrainianIdentityErrorDescriber>()
            .AddPasswordValidator<MaximumLengthPasswordValidator>()
            .AddPasswordValidator<CommonPasswordValidator>()
            .AddPasswordValidator<PwnedPasswordValidator>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<ReplayProtectedAuthenticatorTokenProvider>(TokenOptions.DefaultAuthenticatorProvider)
            .AddSignInManager<AppSignInManager>();
        services.AddAuthentication();
        services.AddHttpClient(PwnedPasswordValidator.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _pwned);
        services.AddHttpContextAccessor();
        services.Configure<PasswordSecurityOptions>(options =>
        {
            options.MaximumLength = 64;
            options.BreachedPasswordsApi = new Uri("https://pwned.test/range/");
        });
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<UserTokenProtector>();
        services.AddSingleton<TimeProvider>(_clock);
        services.AddScoped<IIdentityService, IdentityService>();
        services.AddScoped<AccountLockout>();
        services.AddSingleton<SignInStandings>();
        services.AddScoped<AccountSaves>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        services.AddSingleton<SignInGuardStore>();
        _audit.Register(services);

        // The sign-in's own steps (module Identity): the check of a second factor and the record of a completed sign-in.
        services.AddSingleton<TwoFactorRedemptions>();
        services.AddScoped<KnownDevices>();
        services.AddScoped<SignInFlow>();

        // The real outbox: the notice of a lockout is a row of the master database written with its record.
        services.Configure<EmailOptions>(static options =>
        {
            options.PickupDirectory = "not-used-by-these-tests";
            options.SiteUrl = "https://odc.test";
        });
        services.AddSingleton<EmailQueue>();
        services.AddScoped<DeliveredMessage>();
        services.AddScoped<EmailWakeInterceptor>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        _services = services.BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
    }

    /// <summary>
    /// Gets the identity service.
    /// </summary>
    private IIdentityService Identity => _scope.ServiceProvider.GetRequiredService<IIdentityService>();

    /// <summary>
    /// Gets the user manager.
    /// </summary>
    private UserManager<User> Users => _scope.ServiceProvider.GetRequiredService<UserManager<User>>();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
        _pwned.Dispose();
    }

    [Fact]
    public async Task An_account_is_created_without_a_password_and_waits_for_activation()
    {
        var user = new User("new@example.com", "Нова", "Людина", null);

        Assert.True((await Identity.CreateAsync(user)).IsSuccess);

        Assert.True(user.AwaitsActivation);
        Assert.NotNull(await Users.FindByEmailAsync("NEW@example.com"));
    }

    [Theory]
    [InlineData("ivan@пошта.укр")]
    [InlineData("Ivan@ПОШТА.УКР")]
    [InlineData("ivan@xn--80a1acn3a.xn--j1amh")]
    public async Task An_account_is_found_by_every_spelling_of_its_domain(string typed)
    {
        // Review R1-Z04 = R4-Z02: the account keeps the ASCII form, and Identity's own normalizer knew only upper case, so
        // the owner of an address in .укр could not sign in with the address they know.
        var user = await CreateAsync("ivan@xn--80a1acn3a.xn--j1amh");

        Assert.Equal(user.Id, (await Users.FindByEmailAsync(typed))?.Id);
        Assert.Equal(user.Id, (await Users.FindByNameAsync(typed))?.Id);
    }

    [Theory]
    [InlineData("ivan@пошта.укр", true)]
    [InlineData("іван@example.com", false)]
    public async Task An_account_left_with_an_old_address_is_out_of_reach_until_the_address_changes(string address, bool taken)
    {
        // Review round 10: what the start's warning about such accounts says (StoredAddresses) is what Identity does. Another
        // account has the address in the cabinet's form, or the mailbox is outside ASCII.
        var holder = await CreateAsync("ivan@xn--80a1acn3a.xn--j1amh");
        var key = new UpperInvariantLookupNormalizer().NormalizeEmail(address);
        var id = Guid.Empty;
        await using (var scope = _services.CreateAsyncScope())
        {
            var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var old = new User(address, "Стара", "Адреса", null) { NormalizedEmail = key, NormalizedUserName = key, SecurityStamp = Guid.NewGuid().ToString() };
            master.Users.Add(old);
            await master.SaveChangesAsync(TestContext.Current.CancellationToken);
            id = old.Id;
        }

        // The address finds the other account, so this one neither signs in nor activates; where it finds this one, the
        // second factor fails, since the mark of the used code is not saved.
        Assert.Equal(taken ? holder.Id : id, (await Users.FindByEmailAsync(address))?.Id);
        var user = (await Users.FindByIdAsync(id.ToString()))!;
        Assert.False((await Users.SetAuthenticationTokenAsync(user, "provider", "name", "value")).Succeeded);

        // It is neither blocked nor are its sessions ended or its password removed.
        user.SetActive(false);
        Assert.False((await Identity.UpdateAsync(user)).IsSuccess);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Identity.InvalidateSessionsAsync(user));
        Assert.False((await Identity.RemovePasswordAsync(user)).IsSuccess);
        Assert.True((await StoredAsync(id)).IsActive);

        // With another address, what the user's card saves, it is an account like any other.
        await using var later = _services.CreateAsyncScope();
        var users = later.ServiceProvider.GetRequiredService<UserManager<User>>();
        user = (await users.FindByIdAsync(id.ToString()))!;
        user.ChangeEmail("stara@example.com");
        user.SetActive(false);
        Assert.True((await later.ServiceProvider.GetRequiredService<IIdentityService>().UpdateAsync(user)).IsSuccess);
        await later.ServiceProvider.GetRequiredService<IIdentityService>().InvalidateSessionsAsync(user);
        Assert.False((await StoredAsync(id)).IsActive);
    }

    [Fact]
    public async Task A_second_account_with_the_same_e_mail_is_refused_in_Ukrainian()
    {
        await CreateAsync("same@example.com");

        var result = await Identity.CreateAsync(new User("same@example.com", "Інша", "Людина", null));

        Assert.Equal(ErrorType.Validation, result.Error?.Type);
        Assert.Equal("identity", result.Error?.Code);
        Assert.Contains("Адреса «same@example.com» вже використовується.", result.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_password_changes_with_the_right_current_one_and_ends_other_sessions()
    {
        var user = await CreateAsync("p@example.com", Password);
        var stamp = user.SecurityStamp;

        var result = await Identity.ChangePasswordAsync(user, Password, "Another-Strong-Pass-77");

        Assert.True(result.IsSuccess);
        Assert.NotEqual(stamp, user.SecurityStamp);
        Assert.True(await Users.CheckPasswordAsync(user, "Another-Strong-Pass-77"));
    }

    [Fact]
    public async Task A_wrong_current_password_counts_toward_the_lockout()
    {
        var user = await CreateAsync("p@example.com", Password);

        var result = await Identity.ChangePasswordAsync(user, "Wrong-Password-123", "Another-Strong-Pass-77");

        Assert.Equal("Неправильний поточний пароль.", result.Error?.Message);
        Assert.Equal(1, await Users.GetAccessFailedCountAsync(user));
    }

    [Fact]
    public async Task After_five_wrong_guesses_even_the_right_password_cannot_change_it()
    {
        var user = await CreateAsync("p@example.com", Password);
        for (var i = 0; i < 5; i++)
        {
            await Identity.ChangePasswordAsync(user, $"Wrong-Password-{i}00", "Another-Strong-Pass-77");
        }

        var result = await Identity.ChangePasswordAsync(user, Password, "Another-Strong-Pass-77");

        Assert.Equal("Забагато невдалих спроб. Спробуйте пізніше.", result.Error?.Message);
        Assert.True(await Users.CheckPasswordAsync(user, Password));
    }

    [Theory]
    [InlineData("Short-1a", "Пароль має містити щонайменше 12 символів.")]
    [InlineData("Password1234", "Цей пароль легко вгадати")]
    [InlineData("Aa1Aa1Aa1Aa1Aa1", "Цей пароль легко вгадати")]
    public async Task A_new_password_must_follow_the_rules(string password, string message)
    {
        var user = await CreateAsync("p@example.com", Password);

        var result = await Identity.ChangePasswordAsync(user, Password, password);

        Assert.Contains(message, result.Error?.Message, StringComparison.Ordinal);
        Assert.True(await Users.CheckPasswordAsync(user, Password));
    }

    [Theory]
    [InlineData("Чотири зелені жаби п'ють каву 7")]
    [InlineData("чотири зелені жаби п'ють каву")]
    [InlineData("no upper case and no digits in here")]
    public async Task A_phrase_of_any_letters_is_accepted(string phrase)
    {
        // Audit AUTH-08: the rules of composition knew only Latin letters, so the best passwords were refused.
        var user = await CreateAsync("p@example.com", Password);

        Assert.True((await Identity.ChangePasswordAsync(user, Password, phrase)).IsSuccess);
        Assert.True(await Users.CheckPasswordAsync(user, phrase));
    }

    [Fact]
    public async Task A_password_opens_the_sign_in_however_the_keyboard_composes_its_letters()
    {
        const string phrase = "Йоржі їдять солодкий пиріг";
        var user = await CreateAsync("p@example.com", phrase.Normalize(NormalizationForm.FormD));

        Assert.True(await Users.CheckPasswordAsync(user, phrase.Normalize(NormalizationForm.FormC)));
        Assert.True(await Users.CheckPasswordAsync(user, phrase.Normalize(NormalizationForm.FormD)));
    }

    [Theory]
    [InlineData(Password)]
    [InlineData("И\u0306оржі їдять солодкий пиріг")]
    public async Task A_right_password_with_an_old_hash_is_hashed_again_and_ends_no_sign_in(string password)
    {
        // Audit AUTH-07: a hash of Identity's 100 000 iterations, the second one of a password typed with a combining letter
        // before passwords were normalized. Identity's own rehash changes the security stamp, which ends every sign-in.
        var user = await CreateAsync("p@example.com", Password);
        var former = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 100_000 })).HashPassword(user, password);
        await _scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users
            .Where(u => u.Id == user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(static u => u.PasswordHash, former), TestContext.Current.CancellationToken);
        await using var later = _services.CreateAsyncScope();
        var users = later.ServiceProvider.GetRequiredService<UserManager<User>>();
        var signingIn = (await users.FindByIdAsync(user.Id.ToString()))!;

        Assert.False(await users.CheckPasswordAsync(signingIn, "Wrong-Password-123"));
        Assert.Equal(former, (await StoredAsync(user.Id)).PasswordHash);
        Assert.True(await users.CheckPasswordAsync(signingIn, password));

        var stored = await StoredAsync(user.Id);
        Assert.Equal(CabinetPasswordHasher.Iterations, CabinetPasswordHasher.IterationsOf(stored.PasswordHash!));
        Assert.Equal(user.SecurityStamp, stored.SecurityStamp);
        Assert.Equal(user.ConcurrencyStamp, stored.ConcurrencyStamp);

        // The request goes on with the account: its next save neither loses a race nor writes the old hash back.
        Assert.True((await users.SetTwoFactorEnabledAsync(signingIn, false)).Succeeded);
        Assert.Equal(stored.PasswordHash, (await StoredAsync(user.Id)).PasswordHash);
        Assert.True(await users.CheckPasswordAsync(signingIn, password));
    }

    [Theory]
    [InlineData("Іваненко-2026-Київ")]
    [InlineData("p.owner-2026!!")]
    [InlineData("Пароль-Березень-26")]
    [InlineData("gfhjkmgfhjkm")]
    [InlineData("qwertyuiop123")]
    public async Task A_common_password_is_refused_even_when_the_breach_service_is_down(string password)
    {
        // Audit AUTH-10: an outage left only the rules of composition, which «Password1234» follows.
        var user = new User("p.owner@example.com", "Іваненко", "Іван", null);
        Assert.True((await Users.CreateAsync(user, Password)).Succeeded);
        _pwned.Status = HttpStatusCode.ServiceUnavailable;

        var result = await Identity.ChangePasswordAsync(user, Password, password);

        Assert.Contains("Цей пароль легко вгадати", result.Error?.Message, StringComparison.Ordinal);
        Assert.True(await Users.CheckPasswordAsync(user, Password));
    }

    [Fact]
    public async Task A_password_longer_than_the_limit_is_refused()
    {
        var user = await CreateAsync("p@example.com", Password);

        var result = await Identity.ChangePasswordAsync(user, Password, "Aa1-" + new string('x', 61));

        Assert.Contains("Пароль не може бути довшим за 64 символів.", result.Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_password_found_in_breaches_is_refused_and_only_the_hash_prefix_leaves_the_server()
    {
        var user = await CreateAsync("p@example.com", Password);
        const string breached = "Breached-Password-2024";
        var hash = RangeHash(breached);
        _pwned.Answer = $"0000000000000000000000000000000000A:0\r\n{hash[5..]}:31337\r\n";

        var result = await Identity.ChangePasswordAsync(user, Password, breached);

        Assert.Equal("Цей пароль трапляється у відомих витоках даних. Оберіть інший.", result.Error?.Message);
        var request = Assert.Single(_pwned.Requests);
        Assert.Equal($"https://pwned.test/range/{hash[..5]}", request.Url);
        Assert.True(request.Padded);
    }

    [Fact]
    public async Task Padding_lines_with_a_zero_count_are_not_breaches()
    {
        var user = await CreateAsync("p@example.com", Password);
        const string candidate = "Fresh-Password-2026";
        var hash = RangeHash(candidate);
        _pwned.Answer = $"{hash[5..]}:0\r\n";

        Assert.True((await Identity.ChangePasswordAsync(user, Password, candidate)).IsSuccess);
    }

    [Fact]
    public async Task When_the_breach_service_is_down_the_password_is_accepted()
    {
        var user = await CreateAsync("p@example.com", Password);
        _pwned.Status = HttpStatusCode.ServiceUnavailable;

        Assert.True((await Identity.ChangePasswordAsync(user, Password, "Fresh-Password-2026")).IsSuccess);
    }

    [Fact]
    public async Task With_the_breach_check_off_no_request_is_made()
    {
        var user = await CreateAsync("p@example.com", Password);
        _scope.ServiceProvider.GetRequiredService<IOptions<PasswordSecurityOptions>>().Value.CheckBreachedPasswords = false;

        Assert.True((await Identity.ChangePasswordAsync(user, Password, "Fresh-Password-2026")).IsSuccess);
        Assert.Empty(_pwned.Requests);
    }

    [Fact]
    public async Task A_password_reset_removes_the_password_and_ends_the_sessions()
    {
        var user = await CreateAsync("p@example.com", Password);
        var stamp = user.SecurityStamp;

        Assert.True((await Identity.RemovePasswordAsync(user)).IsSuccess);

        Assert.True(user.AwaitsActivation);
        Assert.NotEqual(stamp, user.SecurityStamp);
    }

    [Fact]
    public async Task Resetting_an_account_that_already_waits_only_ends_the_sessions()
    {
        var user = await CreateAsync("p@example.com");
        var stamp = user.SecurityStamp;

        Assert.True((await Identity.RemovePasswordAsync(user)).IsSuccess);

        Assert.True(user.AwaitsActivation);
        Assert.NotEqual(stamp, user.SecurityStamp);
    }

    [Fact]
    public async Task A_password_reset_lifts_the_lock_of_the_second_factor_like_an_unlock()
    {
        // Review R1-W02: a guesser of the old password who locked the second factor kept the owner out after the
        // administrator's reset and the activation — the lock and its count of wrong codes in a row survived the reset.
        var (user, secret) = await EnrolledAsync();
        for (var i = 0; i < 6; i++)
        {
            await Identity.VerifyAuthenticatorCodeAsync(user, "000000");
        }

        Assert.True(await Users.IsLockedOutAsync(user));
        var guards = _services.GetRequiredService<SignInGuardStore>();
        var address = SignInGuardStore.AddressKey(user.NormalizedEmail);
        await guards.ReserveAsync(address, new SignInGuardLimits(1, TimeSpan.FromHours(1), TimeSpan.FromMinutes(15)), TestContext.Current.CancellationToken);
        Assert.NotNull(await guards.LockedUntilAsync(address, TestContext.Current.CancellationToken));

        Assert.True((await Identity.RemovePasswordAsync(user)).IsSuccess);

        // In the save that removed the password: the database holds no lock and no count.
        var stored = await StoredAsync(user.Id);
        Assert.True(stored.AwaitsActivation);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.Null(await guards.LockedUntilAsync(address, TestContext.Current.CancellationToken));

        // A wrong code after the reset starts a new count of one, not a lock twice as long.
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        Assert.False(await Users.IsLockedOutAsync(user));
        Assert.Equal(1, await Users.GetAccessFailedCountAsync(user));
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
    }

    [Fact]
    public async Task Ending_all_sessions_changes_the_security_stamp()
    {
        var user = await CreateAsync("p@example.com", Password);
        var stamp = user.SecurityStamp;

        await Identity.InvalidateSessionsAsync(user);

        Assert.NotEqual(stamp, user.SecurityStamp);
    }

    [Fact]
    public async Task The_current_authenticator_code_is_accepted_once_with_spaces_or_dashes()
    {
        var (user, secret) = await EnrolledAsync();
        var code = Code(secret, 0);

        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, $"{code[..3]} {code[3..]}"));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, $"{code[..3]}-{code[3..]}"));
    }

    [Fact]
    public async Task The_code_of_the_neighbouring_step_is_accepted_but_not_older_ones()
    {
        var (user, secret) = await EnrolledAsync();

        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, -2)));
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, -1)));
    }

    [Fact]
    public async Task After_a_code_is_used_older_codes_of_the_window_are_refused_too()
    {
        var (user, secret) = await EnrolledAsync();

        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 1)));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));

        _clock.Advance(TimeSpan.FromSeconds(60));
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("+12345")]
    [InlineData("")]
    public async Task Malformed_codes_are_refused_and_counted(string code)
    {
        var (user, _) = await EnrolledAsync();

        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, code));
        Assert.Equal(1, await Users.GetAccessFailedCountAsync(user));
    }

    [Fact]
    public async Task A_right_code_resets_the_failure_count()
    {
        var (user, secret) = await EnrolledAsync();
        await Identity.VerifyAuthenticatorCodeAsync(user, "000000");

        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
        Assert.Equal(0, await Users.GetAccessFailedCountAsync(user));
    }

    [Fact]
    public async Task A_locked_out_account_cannot_confirm_with_a_right_code_until_unlocked()
    {
        var (user, secret) = await EnrolledAsync();
        for (var i = 0; i < 5; i++)
        {
            await Identity.VerifyAuthenticatorCodeAsync(user, "000000");
        }

        Assert.True(await Users.IsLockedOutAsync(user));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));

        // Wrong passwords from everywhere locked the address for new devices too.
        var guards = _services.GetRequiredService<SignInGuardStore>();
        var address = SignInGuardStore.AddressKey(user.NormalizedEmail);
        await guards.ReserveAsync(address, new SignInGuardLimits(1, TimeSpan.FromHours(1), TimeSpan.FromMinutes(15)), TestContext.Current.CancellationToken);
        Assert.NotNull(await guards.LockedUntilAsync(address, TestContext.Current.CancellationToken));

        await Identity.UnlockAsync(user);
        Assert.False(await Users.IsLockedOutAsync(user));
        Assert.Null(await guards.LockedUntilAsync(address, TestContext.Current.CancellationToken));
        Assert.Equal(0, await Users.GetAccessFailedCountAsync(user));
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
    }

    [Fact]
    public async Task Parallel_wrong_codes_are_all_counted_and_no_more_than_the_limit_is_checked()
    {
        // Review R1-Q01: Identity counted a failure in memory and saved the row, so parallel failures lost their counts on
        // the concurrency stamp and far more than five codes were checked. Every attempt is now reserved atomically first.
        var (user, _) = await EnrolledAsync();
        using var gate = new Barrier(16);
        var guesses = Enumerable.Range(0, 16).Select(i => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var identity = scope.ServiceProvider.GetRequiredService<IIdentityService>();
            var own = (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(user.Id.ToString()))!;
            Assert.True(gate.SignalAndWait(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "Not every request came to the start: one failed before it.");
            return await identity.VerifyAuthenticatorCodeAsync(own, $"00000{i % 10}");
        }));
        Assert.All(await Task.WhenAll(guesses), Assert.False);

        await using var check = _services.CreateAsyncScope();
        var stored = await check.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
        Assert.Equal(5, stored.AccessFailedCount);
        Assert.NotNull(stored.LockoutEnd);
        Assert.True(stored.LockoutEnd > _clock.GetUtcNow());

        // Only the attempt that locked it tells the owner (review R1-V03).
        Assert.Single(await NoticesAsync());
    }

    [Fact]
    public async Task A_lockout_gives_one_try_per_lockout_while_the_failures_stay_at_the_threshold()
    {
        var (user, secret) = await EnrolledAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        // The lockout ended (an administrator's unlock would also reset the count): the count stays, so one wrong code locks
        // it again at once.
        user.LockoutEnd = _clock.GetUtcNow().AddSeconds(-1);
        Assert.True((await Users.UpdateAsync(user)).Succeeded);
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        Assert.True(await Users.IsLockedOutAsync(user));
        Assert.Equal(6, await Users.GetAccessFailedCountAsync(user));

        user.LockoutEnd = _clock.GetUtcNow().AddSeconds(-1);
        Assert.True((await Users.UpdateAsync(user)).Succeeded);
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
        Assert.Equal(0, await Users.GetAccessFailedCountAsync(user));
        Assert.False(await Users.IsLockedOutAsync(user));
    }

    [Fact]
    public async Task Every_lock_past_the_threshold_lasts_twice_as_long_up_to_a_day()
    {
        // Review R1-V03: the lock had no growth and no ceiling, so a guesser who knew the password got a try every
        // quarter of an hour for ever. Every lock past the threshold now doubles, up to Authentication:Lockout:LongestLockout.
        var (user, _) = await EnrolledAsync();
        for (var i = 0; i < 4; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        var minutes = new List<double>();
        for (var lockout = 0; lockout < 9; lockout++)
        {
            var at = _clock.GetUtcNow();
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
            var stored = await StoredAsync(user.Id);
            minutes.Add((stored.LockoutEnd!.Value - at).TotalMinutes);
            _clock.Advance(stored.LockoutEnd.Value - at + TimeSpan.FromSeconds(1));
        }

        Assert.Equal([15, 30, 60, 120, 240, 480, 960, 1440, 1440], minutes);
        Assert.Equal(13, (await StoredAsync(user.Id)).AccessFailedCount);
    }

    [Fact]
    public async Task A_lock_tells_the_owner_by_e_mail_at_most_once_an_hour()
    {
        // Review R1-V03: the owner never learned that someone who knows the password was guessing the second factor.
        var (user, _) = await EnrolledAsync();
        for (var i = 0; i < 4; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        Assert.Empty(await NoticesAsync());
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        var notice = Assert.Single(await NoticesAsync());
        Assert.Equal(user.Email, notice.To);
        Assert.Equal("Вхід до КОД тимчасово заблоковано", notice.Subject);
        Assert.Contains("Неправильних спроб поспіль", notice.Text, StringComparison.Ordinal);
        var first = await StoredAsync(user.Id);
        Assert.Equal(_clock.GetUtcNow(), first.LockoutNoticeSentAt);

        // The next lock within the hour tells nobody again; the one after it does.
        _clock.Advance(TimeSpan.FromMinutes(16));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        Assert.Single(await NoticesAsync());

        _clock.Advance(TimeSpan.FromMinutes(31));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        Assert.Single(await NoticesAsync());

        _clock.Advance(TimeSpan.FromMinutes(61));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        Assert.Equal(2, (await NoticesAsync()).Count);
    }

    [Fact]
    public async Task A_wrong_current_password_that_locks_the_account_tells_the_owner()
    {
        var user = await CreateAsync("p@example.com", Password);
        for (var i = 0; i < 5; i++)
        {
            Assert.False((await Identity.ChangePasswordAsync(user, "Wrong-Password-123", "Another-Strong-Pass-77")).IsSuccess);
        }

        Assert.Equal(user.Email, Assert.Single(await NoticesAsync()).To);
    }

    [Fact]
    public async Task A_right_code_is_accepted_when_a_parallel_attempt_changed_the_account_before_its_marker_was_saved()
    {
        // Review R1-V04: the reservation of a parallel attempt changes the account's concurrency stamp; the save of the
        // replay marker failed on it and the right code was counted as wrong.
        var (user, secret) = await EnrolledAsync();
        await ParallelAttemptAsync(user.Id);

        Assert.True(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)));

        // The marker is stored, the replay refused, and the request's later saves go through.
        Assert.False(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)));
        user.SetLanguage("en");
        Assert.True((await Users.UpdateAsync(user)).Succeeded);
        Assert.Equal(1, (await StoredAsync(user.Id)).AccessFailedCount);
    }

    [Fact]
    public async Task A_code_another_request_used_meanwhile_stays_refused_after_the_lost_race()
    {
        // Review R1-V04: the save made again after a lost race checks the code again on the marker as the database holds
        // it, so of two parallel requests with the same code only one succeeds.
        var (user, secret) = await EnrolledAsync();
        Assert.True(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, -1)));

        // This request holds the marker of step -1; another one uses the code of step 0 meanwhile.
        await using (var other = _services.CreateAsyncScope())
        {
            var manager = other.ServiceProvider.GetRequiredService<UserManager<User>>();
            var own = (await manager.FindByIdAsync(user.Id.ToString()))!;
            Assert.True(await manager.VerifyTwoFactorTokenAsync(own, manager.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)));
        }

        Assert.False(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)));
        Assert.True(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 1)));
    }

    [Fact]
    public async Task Ending_all_sessions_while_a_parallel_attempt_changed_the_account_changes_the_stored_stamp()
    {
        // Review R1-V04: the failed save of the new stamp was ignored, so the sessions went on while the caller said they
        // had ended.
        var (user, _) = await EnrolledAsync();
        var stamp = (await StoredAsync(user.Id)).SecurityStamp;
        await ParallelAttemptAsync(user.Id);

        await Identity.InvalidateSessionsAsync(user);

        Assert.NotEqual(stamp, (await StoredAsync(user.Id)).SecurityStamp);
    }

    [Fact]
    public async Task An_unlock_while_another_request_changed_the_account_lifts_the_stored_lock()
    {
        var (user, _) = await EnrolledAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        await using (var other = _services.CreateAsyncScope())
        {
            var manager = other.ServiceProvider.GetRequiredService<UserManager<User>>();
            var own = (await manager.FindByIdAsync(user.Id.ToString()))!;
            own.SetLanguage("en");
            Assert.True((await manager.UpdateAsync(own)).Succeeded);
        }

        await Identity.UnlockAsync(user);

        var stored = await StoredAsync(user.Id);
        Assert.Null(stored.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.Equal("en", stored.Language);
    }

    [Fact]
    public async Task A_recorded_sign_in_is_saved_again_after_a_parallel_attempt_and_leaves_the_request_able_to_save()
    {
        // Review R1-V04: SignInFlow.RecordSignInAsync ignored the failed save, which stayed in the change tracker, so the
        // save of the audit entry after it failed and the owner with a right code got 409. Review R1-Y05: this test called
        // AccountSaves directly; it records the sign-in through the flow itself now.
        var (user, _) = await EnrolledAsync();
        await ParallelAttemptAsync(user.Id);
        var flow = _scope.ServiceProvider.GetRequiredService<SignInFlow>();
        var moment = _clock.GetUtcNow();

        await flow.RecordSignInAsync(user, "authenticator", TestContext.Current.CancellationToken);

        var stored = await StoredAsync(user.Id);
        Assert.Equal(moment, stored.LastSignInAt);
        Assert.Equal(0, stored.AccessFailedCount);
        Assert.Equal((AuditActions.SignIn, "authenticator"), Assert.Single(_audit.Entries));
        var master = _scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        Assert.Equal(EntityState.Unchanged, master.Entry(user).State);
        master.MediaFiles.Add(new MediaFile(Guid.NewGuid(), MediaPurpose.Avatar, user.Id, 100, 320, 320));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_right_code_checked_after_an_administrator_blocked_the_account_keeps_it_blocked_and_its_new_stamp()
    {
        // Review R1-Y01: the reservation of the attempt gave the request's stale account the row's new concurrency stamp,
        // so the save of the code's marker (Identity writes every column) went through and wrote the account as the
        // request had read it: active again, with the security stamp every ended session is bound to.
        var (user, secret) = await EnrolledAsync();
        var blocked = await BlockElsewhereAsync(user.Id);
        var lockout = _scope.ServiceProvider.GetRequiredService<AccountLockout>();

        var reservation = await lockout.ReserveAsync(user, TestContext.Current.CancellationToken);
        Assert.True(reservation.Allowed);
        Assert.False(reservation.Current);
        Assert.True(await Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)));
        await lockout.ReleaseAsync(user, reservation, TestContext.Current.CancellationToken);

        var stored = await StoredAsync(user.Id);
        Assert.False(stored.IsActive);
        Assert.Equal(blocked, stored.SecurityStamp);
        Assert.Equal(0, stored.AccessFailedCount);

        // An account the request read after the change is current: it takes the new stamp and saves as usual.
        var fresh = (await Users.FindByIdAsync(user.Id.ToString()))!;
        var again = await lockout.ReserveAsync(fresh, TestContext.Current.CancellationToken);
        Assert.True(again.Current);
        await lockout.ReleaseAsync(fresh, again, TestContext.Current.CancellationToken);
        fresh.SetLanguage("en");
        Assert.True((await Users.UpdateAsync(fresh)).Succeeded);
    }

    [Fact]
    public async Task A_step_up_code_after_an_administrator_blocked_the_account_reads_it_again_and_undoes_nothing()
    {
        // Review R1-Y01 through the identity service (the step-up of a change of the e-mail, a current password): the
        // request reads the account again before it checks the answer, so it decides on the blocked account.
        var (user, secret) = await EnrolledAsync();
        var blocked = await BlockElsewhereAsync(user.Id);

        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));

        Assert.False(user.IsActive);
        var stored = await StoredAsync(user.Id);
        Assert.False(stored.IsActive);
        Assert.Equal(blocked, stored.SecurityStamp);
    }

    [Fact]
    public async Task A_sign_in_whose_account_was_blocked_while_its_code_was_checked_issues_no_session()
    {
        // Review R1-Y01 through the sign-in: the check reads the changed account again and finds the sign-in over (review
        // R1-Z01), so a right code neither unblocks the account nor signs in a blocked one. The rest is in SignInSessionTests.
        var (user, secret) = await EnrolledAsync();
        var blocked = await BlockElsewhereAsync(user.Id);
        var flow = _scope.ServiceProvider.GetRequiredService<SignInFlow>();

        var pending = new PendingSecondFactor(user, new PendingSignInToken("token", _clock.GetUtcNow().AddMinutes(5)), user.SecurityStamp!);
        var outcome = await flow.CheckAsync(pending, () => Users.VerifyTwoFactorTokenAsync(user, Users.Options.Tokens.AuthenticatorTokenProvider, Code(secret, 0)), TestContext.Current.CancellationToken);
        var completed = await flow.CompleteAsync(pending, rememberMe: false, "authenticator", TestContext.Current.CancellationToken);

        Assert.Equal(SecondFactorOutcome.Ended, outcome);
        Assert.Equal(SignInFlow.NoPendingSignIn().Code, completed.Error?.Code);
        var stored = await StoredAsync(user.Id);
        Assert.False(stored.IsActive);
        Assert.Equal(blocked, stored.SecurityStamp);
        Assert.Null(stored.LastSignInAt);
        Assert.DoesNotContain(_audit.Entries, static e => e.Action == AuditActions.SignIn);
    }

    [Fact]
    public async Task A_change_of_the_address_closes_its_activation_requests_while_a_check_of_a_code_is_under_way()
    {
        // Review R1-X02: the requests were closed as tracked entities with their row version, so a check of a code that
        // counted itself between the read and the save failed the whole change, five times in a row (409). The check waits
        // for the lock of the address now and finds the request closed.
        var user = await CreateAsync("former@example.com");
        var hash = AccountActivationService.HashEmail("FORMER@EXAMPLE.COM");
        await AddRequestAsync(hash, user.Id);
        var activation = _scope.ServiceProvider.GetRequiredService<IActivationRequests>();
        Task<bool>? check = null;
        var runs = 0;

        var result = await Identity.UpdateAsync(user, async () =>
        {
            runs++;
            var previous = user.Email;
            user.ChangeEmail("current@example.com");
            await activation.CloseForChangedEmailAsync(user, previous, TestContext.Current.CancellationToken);
            check ??= CheckElsewhereAsync(hash);
            await Assert.ThrowsAsync<TimeoutException>(() => check.WaitAsync(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
            return Result.Success();
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(1, runs);
        Assert.False(await check!);
        Assert.Equal("current@example.com", (await StoredAsync(user.Id)).Email);
    }

    [Fact]
    public async Task A_change_that_ends_the_sign_ins_is_one_save_and_a_refused_one_ends_none()
    {
        // Review SF-9: an account was blocked by one save and its sign-ins ended by another.
        var user = await CreateAsync("blocked@example.com");
        var before = (await StoredAsync(user.Id)).SecurityStamp;

        var refused = await Identity.UpdateAndEndSessionsAsync(user, static () => Task.FromResult<Result>(Error.Validation("Ні.")));

        Assert.False(refused.IsSuccess);
        Assert.Equal(before, (await StoredAsync(user.Id)).SecurityStamp);

        // A save lost to a parallel attempt is made again whole: the state and the stamp together.
        await ParallelAttemptAsync(user.Id);
        var runs = 0;
        var blocked = await Identity.UpdateAndEndSessionsAsync(user, () =>
        {
            runs++;
            user.SetActive(false);
            return Task.FromResult(Result.Success());
        });

        Assert.True(blocked.IsSuccess, blocked.Error?.Message);
        Assert.Equal(2, runs);
        var stored = await StoredAsync(user.Id);
        Assert.False(stored.IsActive);
        Assert.NotEqual(before, stored.SecurityStamp);
    }

    [Fact]
    public async Task A_change_of_the_address_goes_on_after_a_check_that_counted_itself_on_the_account()
    {
        var user = await CreateAsync("former@example.com");
        var hash = AccountActivationService.HashEmail("FORMER@EXAMPLE.COM");
        await AddRequestAsync(hash, user.Id);
        await ParallelAttemptAsync(user.Id);
        var activation = _scope.ServiceProvider.GetRequiredService<IActivationRequests>();
        var runs = 0;

        var result = await Identity.UpdateAsync(user, async () =>
        {
            runs++;
            var previous = user.Email;
            user.ChangeEmail("current@example.com");
            await activation.CloseForChangedEmailAsync(user, previous, TestContext.Current.CancellationToken);
            return Result.Success();
        });

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Equal(2, runs);
        Assert.Equal("current@example.com", (await StoredAsync(user.Id)).Email);
        Assert.NotNull((await RequestAsync(hash)).CodeEndedAt);
    }

    [Fact]
    public async Task A_refused_change_of_the_address_leaves_its_activation_requests_open()
    {
        // The statement that closes them belongs to the transaction of the change.
        var user = await CreateAsync("former@example.com");
        var hash = AccountActivationService.HashEmail("FORMER@EXAMPLE.COM");
        await AddRequestAsync(hash, user.Id);
        var activation = _scope.ServiceProvider.GetRequiredService<IActivationRequests>();

        var result = await Identity.UpdateAsync(user, async () =>
        {
            var previous = user.Email;
            user.ChangeEmail("current@example.com");
            await activation.CloseForChangedEmailAsync(user, previous, TestContext.Current.CancellationToken);
            return Error.Validation("Ні.");
        });

        Assert.Equal("Ні.", result.Error?.Message);
        Assert.Null((await RequestAsync(hash)).CodeEndedAt);
        Assert.Equal("former@example.com", (await StoredAsync(user.Id)).Email);
        await Assert.ThrowsAsync<InvalidOperationException>(() => activation.CloseForChangedEmailAsync(user, "former@example.com", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_notice_queued_with_a_reset_of_the_authenticator_is_written_once_after_a_lost_race()
    {
        // Review R1-X02: the owner hears of the reset, once, whatever saves it took.
        var (user, _) = await EnrolledAsync();
        await ParallelAttemptAsync(user.Id);
        var outbox = _scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
        outbox.Enqueue(AccountEmails.AuthenticatorReset(user, "https://odc.test"));

        Assert.True((await Identity.ResetAuthenticatorAsync(user)).IsSuccess);

        Assert.Equal("Автентифікатор КОД скинуто", Assert.Single(await NoticesAsync()).Subject);
        Assert.False((await StoredAsync(user.Id)).TwoFactorEnabled);
    }

    [Fact]
    public async Task A_lock_notice_claimed_while_another_request_held_the_account_is_not_written_back_by_it()
    {
        // Review R1-W04: the claim of the notice changed no concurrency stamp, so a request that had read the account
        // before it saved the former moment back, and the next lock within the hour mailed the owner again.
        var (user, _) = await EnrolledAsync();
        for (var i = 0; i < 4; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        // The fifth wrong answer locks; another request reads the account between the lock and the claim of its notice.
        var lockout = _scope.ServiceProvider.GetRequiredService<AccountLockout>();
        var reservation = await lockout.ReserveAsync(user, TestContext.Current.CancellationToken);
        Assert.True(reservation.Locks);
        await using var stale = _services.CreateAsyncScope();
        var staleUsers = stale.ServiceProvider.GetRequiredService<UserManager<User>>();
        var held = (await staleUsers.FindByIdAsync(user.Id.ToString()))!;
        await lockout.NotifyAsync(user, reservation, TestContext.Current.CancellationToken);

        var claimed = (await StoredAsync(user.Id)).LockoutNoticeSentAt;
        Assert.NotNull(claimed);
        held.SetLanguage("en");
        Assert.False((await staleUsers.UpdateAsync(held)).Succeeded);
        Assert.Equal(claimed, (await StoredAsync(user.Id)).LockoutNoticeSentAt);
    }

    [Fact]
    public async Task Wrong_answers_that_lock_the_account_are_audited_as_a_lock()
    {
        // Review R1-W04: only the sign-in audited the lock its wrong code started; a wrong current password or step-up
        // code locked the account without a trace beyond the owner's e-mail.
        var (user, _) = await EnrolledAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "000000"));
        }

        var locked = Assert.Single(_audit.Entries, static e => e.Action == AuditActions.LockedOut);
        Assert.StartsWith("Неправильний код підтвердження. Неправильних спроб поспіль: 5", locked.Details, StringComparison.Ordinal);

        var other = await CreateAsync("password@example.com", Password);
        for (var i = 0; i < 5; i++)
        {
            Assert.False((await Identity.ChangePasswordAsync(other, "Wrong-Password-1234", "Another-Horse-Battery-7")).IsSuccess);
        }

        Assert.Equal(2, _audit.Entries.Count(static e => e.Action == AuditActions.LockedOut));
        Assert.Contains(_audit.Entries, static e => e.Action == AuditActions.LockedOut && e.Details!.StartsWith("Неправильний поточний пароль.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_change_that_keeps_losing_races_is_given_up_with_a_clean_change_tracker()
    {
        var (user, _) = await EnrolledAsync();
        var saves = _scope.ServiceProvider.GetRequiredService<AccountSaves>();
        var runs = 0;

        var result = await saves.SaveAsync(
            user,
            async () =>
            {
                runs++;
                await ParallelAttemptAsync(user.Id);
                user.SetLanguage("en");
                return await Users.UpdateAsync(user);
            },
            TestContext.Current.CancellationToken);

        Assert.True(AccountSaves.IsConflict(result));
        Assert.Equal(AccountSaves.MaxAttempts, runs);
        var master = _scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        Assert.Equal(EntityState.Unchanged, master.Entry(user).State);
        Assert.Null((await StoredAsync(user.Id)).Language);
    }

    [Fact]
    public async Task Without_an_authenticator_no_code_is_valid()
    {
        var user = await CreateAsync("p@example.com", Password);

        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, "123456"));
    }

    [Fact]
    public async Task Ten_recovery_codes_are_issued_each_works_once_and_they_are_stored_encrypted()
    {
        var (user, _) = await EnrolledAsync();

        var codes = await Identity.GenerateRecoveryCodesAsync(user);

        Assert.Equal(10, codes.Count);
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, static code => Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{5}$", code));
        Assert.Equal(10, await Identity.CountRecoveryCodesAsync(user));
        Assert.True((await Users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
        Assert.False((await Users.RedeemTwoFactorRecoveryCodeAsync(user, codes[0])).Succeeded);
        Assert.Equal(9, await Identity.CountRecoveryCodesAsync(user));

        var stored = await _scope.ServiceProvider.GetRequiredService<MasterDbContext>().UserTokens
            .Where(t => t.UserId == user.Id)
            .Select(static t => t.Value)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.All(stored, value => Assert.DoesNotContain(codes[1], value!, StringComparison.Ordinal));
        Assert.All(stored, static value => Assert.True(UserTokenProtector.IsProtected(value) || long.TryParse(value, CultureInfo.InvariantCulture, out _)));
    }

    [Fact]
    public async Task The_database_and_its_keys_together_hold_no_recovery_code()
    {
        // Audit AUTH-09: encrypted codes are readable to whoever holds the database with the keys of Data Protection.
        var (user, _) = await EnrolledAsync();
        var codes = await Identity.GenerateRecoveryCodesAsync(user);

        var decrypted = await Users.GetAuthenticationTokenAsync(user, UserTokenProtector.IdentityProvider, UserTokenProtector.RecoveryCodes);

        Assert.NotNull(decrypted);
        Assert.All(codes, code => Assert.DoesNotContain(code, decrypted, StringComparison.OrdinalIgnoreCase));
        Assert.All(codes, code => Assert.DoesNotContain(code.Replace("-", string.Empty, StringComparison.Ordinal), decrypted, StringComparison.OrdinalIgnoreCase));
        Assert.True((await Users.RedeemTwoFactorRecoveryCodeAsync(user, codes[3].ToLowerInvariant().Replace('-', ' '))).Succeeded);
    }

    [Fact]
    public async Task Recovery_codes_of_an_earlier_version_work_and_the_first_one_used_hashes_the_rest()
    {
        var (user, _) = await EnrolledAsync();
        await Users.SetAuthenticationTokenAsync(user, UserTokenProtector.IdentityProvider, UserTokenProtector.RecoveryCodes, "2B3C4-D5F6G;7H8J9-KMNPQ;RTVWX-Y2B3C");

        Assert.Equal(3, await Identity.CountRecoveryCodesAsync(user));
        Assert.False((await Users.RedeemTwoFactorRecoveryCodeAsync(user, "2B3C4-D5F6H")).Succeeded);
        Assert.False((await Users.RedeemTwoFactorRecoveryCodeAsync(user, "-")).Succeeded);
        Assert.True((await Users.RedeemTwoFactorRecoveryCodeAsync(user, "2B3C4-D5F6G")).Succeeded);

        var decrypted = await Users.GetAuthenticationTokenAsync(user, UserTokenProtector.IdentityProvider, UserTokenProtector.RecoveryCodes);
        Assert.DoesNotContain("7H8J9-KMNPQ", decrypted!, StringComparison.Ordinal);
        Assert.False((await Users.RedeemTwoFactorRecoveryCodeAsync(user, "2B3C4-D5F6G")).Succeeded);
        Assert.True((await Users.RedeemTwoFactorRecoveryCodeAsync(user, "7H8J9-KMNPQ")).Succeeded);
        Assert.Equal(1, await Identity.CountRecoveryCodesAsync(user));
    }

    [Fact]
    public async Task Resetting_the_authenticator_turns_off_two_factor_drops_the_recovery_codes_and_changes_the_key()
    {
        var (user, secret) = await EnrolledAsync();
        await Identity.GenerateRecoveryCodesAsync(user);
        var key = await Users.GetAuthenticatorKeyAsync(user);

        Assert.True((await Identity.ResetAuthenticatorAsync(user)).IsSuccess);

        Assert.False(user.TwoFactorEnabled);
        Assert.Equal(0, await Identity.CountRecoveryCodesAsync(user));
        Assert.NotEqual(key, await Users.GetAuthenticatorKeyAsync(user));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
    }

    [Fact]
    public async Task The_principal_carries_names_language_photo_and_the_resolved_permissions_but_not_the_stored_adjustments()
    {
        var user = await CreateAsync("claims@example.com", Password);
        var photo = Guid.NewGuid();
        var master = _scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.MediaFiles.Add(new MediaFile(photo, MediaPurpose.Avatar, user.Id, 100, 320, 320));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
        user.SetLanguage("en");
        user.SetPhoto(photo);
        await Users.UpdateAsync(user);
        await Users.AddClaimAsync(user, new System.Security.Claims.Claim(PermissionClaimTypes.DeniedPermission, "users.view"));
        await Users.AddClaimAsync(user, new System.Security.Claims.Claim(PermissionClaimTypes.Permission, "audit.view"));
        var factory = new AppUserClaimsPrincipalFactory(
            Users,
            Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
            new FixedPermissions("tickets.manage", "chats.use"),
            new Microsoft.AspNetCore.Http.HttpContextAccessor());

        var principal = await factory.CreateAsync(user);

        Assert.Equal(["chats.use", "tickets.manage"], principal.FindAll(AppClaimTypes.Permission).Select(static c => c.Value));
        Assert.Empty(principal.FindAll(PermissionClaimTypes.DeniedPermission));
        Assert.Equal("Тест Користувач", principal.FindFirst(AppClaimTypes.FullName)?.Value);
        Assert.Equal(user.ShortName, principal.FindFirst(AppClaimTypes.ShortName)?.Value);
        Assert.Equal("en", principal.FindFirst(AppClaimTypes.Language)?.Value);
        Assert.Equal(photo.ToString("N"), principal.FindFirst(AppClaimTypes.Photo)?.Value);
    }

    [Fact]
    public async Task A_replaced_authenticator_takes_the_place_of_the_former_one_once()
    {
        // Audit AUTH-01: a person with a new phone needed an administrator, and an administrator reset their own on the card
        // without any code.
        var (user, former) = await EnrolledAsync();
        var oldCodes = await Identity.GenerateRecoveryCodesAsync(user);
        var key = Identity.NewAuthenticatorKey();
        var secret = Totp.DecodeBase32(key)!;
        var fingerprint = JwtTokenService.StampFingerprint(user.SecurityStamp);
        var stamp = user.SecurityStamp;
        var told = 0;

        // The code of the present authenticator is not one of the new key.
        var wrong = await Identity.ReplaceAuthenticatorAsync(user, new AuthenticatorReplacement(key, Code(former, 0), fingerprint), () => told++);
        Assert.Equal(AuthenticatorReplacementOutcome.WrongCode, wrong.Outcome);
        Assert.Equal(0, told);
        Assert.Equal(1, (await StoredAsync(user.Id)).AccessFailedCount);

        var (outcome, codes) = await Identity.ReplaceAuthenticatorAsync(user, new AuthenticatorReplacement(key, Code(secret, 0), fingerprint), () => told++);
        Assert.Equal(AuthenticatorReplacementOutcome.Replaced, outcome);
        Assert.Equal(1, told);
        Assert.Equal(10, codes.Count);
        var stored = await StoredAsync(user.Id);
        Assert.True(stored.TwoFactorEnabled);
        Assert.NotEqual(stamp, stored.SecurityStamp);

        // The same confirmation replaces nothing again, and the code just used opens nothing.
        var again = await Identity.ReplaceAuthenticatorAsync(user, new AuthenticatorReplacement(key, Code(secret, 0), fingerprint), () => told++);
        Assert.Equal(AuthenticatorReplacementOutcome.Superseded, again.Outcome);
        Assert.Equal(1, told);
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
        Assert.False(await Identity.VerifyAuthenticatorCodeAsync(user, Code(former, 0)));
        Assert.False(await Identity.UseRecoveryCodeAsync(user, oldCodes[0]));
        _clock.Advance(TimeSpan.FromSeconds(30));
        Assert.True(await Identity.VerifyAuthenticatorCodeAsync(user, Code(secret, 0)));
        Assert.True(await Identity.UseRecoveryCodeAsync(user, codes[0]));
        Assert.False(await Identity.UseRecoveryCodeAsync(user, codes[0]));
    }

    [Fact]
    public async Task An_account_changed_since_the_confirmation_gets_no_new_authenticator()
    {
        var (user, former) = await EnrolledAsync();
        var key = Identity.NewAuthenticatorKey();
        var fingerprint = JwtTokenService.StampFingerprint(user.SecurityStamp);
        await BlockElsewhereAsync(user.Id);

        var (outcome, codes) = await Identity.ReplaceAuthenticatorAsync(user, new AuthenticatorReplacement(key, Code(Totp.DecodeBase32(key)!, 0), fingerprint));

        Assert.Equal(AuthenticatorReplacementOutcome.Superseded, outcome);
        Assert.Empty(codes);
        Assert.False((await StoredAsync(user.Id)).IsActive);
        Assert.Equal(former, Totp.DecodeBase32((await Users.GetAuthenticatorKeyAsync(user))!));
    }

    [Fact]
    public async Task A_reset_of_the_authenticator_keeps_the_password_and_remembers_that_the_mailbox_must_be_proven()
    {
        // Audit AUTH-02.
        var (user, _) = await EnrolledAsync();

        Assert.True((await Identity.ResetAuthenticatorAsync(user)).IsSuccess);

        var stored = await StoredAsync(user.Id);
        Assert.False(stored.TwoFactorEnabled);
        Assert.NotNull(stored.PasswordHash);
        Assert.Equal(_clock.GetUtcNow(), stored.AuthenticatorResetAt);
    }

    [Fact]
    public async Task A_principal_without_a_language_or_photo_has_no_such_claims()
    {
        var user = await CreateAsync("plain@example.com", Password);
        var factory = new AppUserClaimsPrincipalFactory(
            Users,
            Microsoft.Extensions.Options.Options.Create(new IdentityOptions()),
            new FixedPermissions(),
            new Microsoft.AspNetCore.Http.HttpContextAccessor());

        var principal = await factory.CreateAsync(user);

        Assert.Null(principal.FindFirst(AppClaimTypes.Language));
        Assert.Null(principal.FindFirst(AppClaimTypes.Photo));
        Assert.Empty(principal.FindAll(AppClaimTypes.Permission));
    }

    /// <summary>
    /// The SHA-1 hash the breached password service is keyed by.
    /// </summary>
    /// <param name="password">The password.</param>
    /// <returns>The upper-case hex hash.</returns>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The range API is keyed by SHA-1.")]
    private static string RangeHash(string password) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));

    /// <summary>
    /// Reads an account as the database holds it.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The stored values.</returns>
    private async Task<User> StoredAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Adds an activation request of an address.
    /// </summary>
    /// <param name="hash">The stored form of the address.</param>
    /// <param name="userId">The account.</param>
    /// <returns>A task.</returns>
    private async Task AddRequestAsync(string hash, Guid userId)
    {
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var now = _clock.GetUtcNow();
        master.Set<ActivationChallenge>().Add(new ActivationChallenge(hash, userId, [1], now, now.AddMinutes(10)));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads the activation request of an address.
    /// </summary>
    /// <param name="hash">The stored form of the address.</param>
    /// <returns>The request.</returns>
    private async Task<ActivationChallenge> RequestAsync(string hash)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<ActivationChallenge>().AsNoTracking().SingleAsync(c => c.EmailHash == hash, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Counts a check of an activation code in a request of its own, as the activation does: under the lock of the address.
    /// </summary>
    /// <param name="hash">The stored form of the address.</param>
    /// <returns>Whether the request of the address was still open.</returns>
    private async Task<bool> CheckElsewhereAsync(string hash)
    {
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        await using var transaction = await master.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await ActivationRequests.LockAsync(master, hash, TestContext.Current.CancellationToken);
        var counted = await master.Set<ActivationChallenge>()
            .Where(c => c.EmailHash == hash && c.CodeEndedAt == null)
            .ExecuteUpdateAsync(static s => s.SetProperty(static c => c.ExpiresAt, static c => c.ExpiresAt.AddSeconds(1)), TestContext.Current.CancellationToken);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
        return counted > 0;
    }

    /// <summary>
    /// Reserves an attempt of a second factor in a request of its own, as a parallel sign-in does: the account's
    /// concurrency stamp changes in the database while this request holds the account it loaded.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>A task.</returns>
    private async Task ParallelAttemptAsync(Guid id)
    {
        await using var other = _services.CreateAsyncScope();
        var own = (await other.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
        Assert.True((await other.ServiceProvider.GetRequiredService<AccountLockout>().ReserveAsync(own, TestContext.Current.CancellationToken)).Allowed);
    }

    /// <summary>
    /// Blocks the account and ends its sessions in a request of its own, as an administrator does, while this request
    /// holds the account it loaded before.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The new security stamp.</returns>
    private async Task<string> BlockElsewhereAsync(Guid id)
    {
        await using var other = _services.CreateAsyncScope();
        var manager = other.ServiceProvider.GetRequiredService<UserManager<User>>();
        var own = (await manager.FindByIdAsync(id.ToString()))!;
        own.SetActive(false);
        Assert.True((await manager.UpdateSecurityStampAsync(own)).Succeeded);
        return (await StoredAsync(id)).SecurityStamp!;
    }

    /// <summary>
    /// Reads the e-mails waiting in the outbox, oldest first.
    /// </summary>
    /// <returns>The messages.</returns>
    private async Task<List<EmailMessage>> NoticesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().OutboxEmails.AsNoTracking().OrderBy(static e => e.CreatedAt).ToListAsync(TestContext.Current.CancellationToken);
        var queue = _services.GetRequiredService<EmailQueue>();
        return [.. rows.Select(row => queue.Open(row.Payload))];
    }

    /// <summary>
    /// Creates an account, optionally with a password.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <param name="password">The password, or null for an account awaiting activation.</param>
    /// <returns>The user.</returns>
    private async Task<User> CreateAsync(string email, string? password = null)
    {
        var user = new User(email, "Тест", "Користувач", null);
        Assert.True((await Identity.CreateAsync(user)).IsSuccess);
        if (password is not null)
        {
            Assert.True((await Users.AddPasswordAsync(user, password)).Succeeded);
        }

        _pwned.Requests.Clear();
        return user;
    }

    /// <summary>
    /// Creates an account with a password and an enrolled authenticator.
    /// </summary>
    /// <returns>The user and the authenticator secret.</returns>
    private async Task<(User User, byte[] Secret)> EnrolledAsync()
    {
        var user = await CreateAsync("totp@example.com", Password);
        await Users.ResetAuthenticatorKeyAsync(user);
        await Users.SetTwoFactorEnabledAsync(user, true);
        return (user, Totp.DecodeBase32((await Users.GetAuthenticatorKeyAsync(user))!)!);
    }

    /// <summary>
    /// The authenticator code of a step relative to now.
    /// </summary>
    /// <param name="secret">The secret.</param>
    /// <param name="offset">The offset in steps.</param>
    /// <returns>The six-digit code.</returns>
    private string Code(byte[] secret, int offset)
        => Totp.Compute(secret, Totp.TimeStep(_clock.GetUtcNow()) + offset).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A clock the test moves.
    /// </summary>
    /// <param name="now">The start time.</param>
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        /// <summary>
        /// The current time.
        /// </summary>
        private DateTimeOffset _now = now;

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => _now;

        /// <summary>
        /// Moves the clock forward.
        /// </summary>
        /// <param name="by">The time to add.</param>
        public void Advance(TimeSpan by) => _now += by;
    }

    /// <summary>
    /// The permissions of an account, a fixed answer.
    /// </summary>
    /// <param name="permissions">The effective permissions.</param>
    private sealed class FixedPermissions(params string[] permissions) : ODC.Platform.Infrastructure.Tenancy.Authorization.IAccountPermissions
    {
        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<string>>(permissions.ToHashSet());
    }

    /// <summary>
    /// The breached password range service.
    /// </summary>
    private sealed class PwnedPasswords : HttpMessageHandler
    {
        /// <summary>
        /// Gets the requests made (address and whether padding was asked for).
        /// </summary>
        public List<(string Url, bool Padded)> Requests { get; } = [];

        /// <summary>
        /// Gets or sets the answer body.
        /// </summary>
        public string Answer { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the answer status.
        /// </summary>
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Headers.TryGetValues("Add-Padding", out var padding) && padding.Contains("true")));
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Answer) });
        }
    }
}
