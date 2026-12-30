using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Ldap.Services;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Services;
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
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The sign-in with the password of an organization's directory: whom it lets in, what it refuses with one and the same
/// answer, which passwords never leave the cabinet, and that the limits of guessing hold for parallel attempts.
/// </summary>
public sealed class DirectorySignInTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>The password of the cabinet.</summary>
    private const string OwnPassword = "Correct-Horse-Battery-9";

    /// <summary>The password of the directory.</summary>
    private const string DirectoryPassword = "Directory-Lantern-44";

    /// <summary>The person's address.</summary>
    private const string Email = "person@people.example";

    /// <summary>The person's identifier in the directory.</summary>
    private static readonly string Subject = FakeDirectory.SubjectOf(new Guid("6b0f4f5e-6f1b-4a34-9d3f-0c5f3a1d2e01"));

    /// <summary>The clock.</summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 9, 9, 0, 0, TimeSpan.Zero));

    /// <summary>The keys' folder.</summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>The audit trail.</summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>The directory.</summary>
    private readonly FakeDirectory _directory = new();

    /// <summary>The log of the sign-in.</summary>
    private readonly RecordingLogger<DirectorySignIn> _log = new();

    /// <summary>What the accounts may do.</summary>
    private readonly StubPermissions _permissions = new();

    /// <summary>The services.</summary>
    private readonly ServiceProvider _services;

    /// <summary>The number of the last client address.</summary>
    private int _lastAddress;

    /// <summary>
    /// Initializes a new instance of the <see cref="DirectorySignInTests"/> class.
    /// </summary>
    /// <param name="database">The database.</param>
    public DirectorySignInTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<MasterDbContext>(options => database.UseMaster(options));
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
            .AddDefaultTokenProviders();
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
        services.AddSingleton<IAccountPermissions>(_permissions);
        services.AddScoped<KnownDevices>();
        services.AddScoped<SignInFlow>();
        services.AddOptions<SignInThrottleOptions>();
        services.AddSingleton<PasswordLane>();
        services.AddSingleton<SignInThrottle>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        services.AddScoped<SignInHandler>();
        services.Configure<EmailOptions>(static options =>
        {
            options.PickupDirectory = "not-used-by-these-tests";
            options.SiteUrl = "https://odc.test";
        });
        services.AddSingleton<EmailQueue>();
        services.AddScoped<DeliveredMessage>();
        services.AddScoped<EmailWakeInterceptor>();
        services.AddScoped<IEmailOutbox, EmailOutbox>();
        services.Configure<LdapOptions>(static options =>
        {
            options.AllowedHosts = [FakeDirectory.Host];
            options.MinimumRequestDuration = TimeSpan.Zero;
        });
        services.AddSingleton<ILdapClient>(_directory);
        services.AddSingleton<LdapLane>();
        services.AddSingleton<SsoSecrets>();
        services.AddScoped<SsoAccounts>();
        services.AddScoped<DirectoryAccounts>();
        services.AddScoped<DirectorySignIn>();
        services.AddSingleton<ILogger<DirectorySignIn>>(_log);
        _audit.Register(services);
        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// Why somebody is not let in.
    /// </summary>
    public enum Refusal
    {
        /// <summary>The password is wrong.</summary>
        WrongPassword,

        /// <summary>The password is empty.</summary>
        EmptyPassword,

        /// <summary>The cabinet has no such account.</summary>
        NoAccount,

        /// <summary>The account is blocked.</summary>
        Blocked,

        /// <summary>The directory has no such person.</summary>
        NobodyThere,

        /// <summary>The directory has two people with the address.</summary>
        TwoPeople,

        /// <summary>The directory names no lasting identifier.</summary>
        NoIdentifier,

        /// <summary>It is not known whether the person administers the platform.</summary>
        PermissionsUnknown,
    }

    /// <summary>Gets the test's token.</summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task The_directorys_password_opens_the_second_factor_and_the_cabinets_one_no_longer_does()
    {
        await AddDirectoryAsync();
        var id = await CreateAsync();
        AddPerson();

        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);
        Assert.Contains(AuditActions.LdapLinked, _audit.Actions());
        Assert.DoesNotContain(AuditActions.SignIn, _audit.Actions());
        Assert.Equal(Subject, await SubjectAsync(id));

        Assert.Equal(SignInFlow.GenericError, (await SignInAsync(OwnPassword)).Error?.Message);
    }

    [Theory]
    [InlineData(Refusal.WrongPassword)]
    [InlineData(Refusal.EmptyPassword)]
    [InlineData(Refusal.NoAccount)]
    [InlineData(Refusal.Blocked)]
    [InlineData(Refusal.NobodyThere)]
    [InlineData(Refusal.TwoPeople)]
    [InlineData(Refusal.NoIdentifier)]
    [InlineData(Refusal.PermissionsUnknown)]
    public async Task Every_refusal_is_the_same_answer_after_the_same_work(Refusal refusal)
    {
        await AddDirectoryAsync();
        var typed = refusal switch
        {
            Refusal.WrongPassword => "Wrong-Password-1",
            Refusal.EmptyPassword => string.Empty,
            _ => DirectoryPassword,
        };
        if (refusal != Refusal.NoAccount)
        {
            await CreateAsync(isActive: refusal != Refusal.Blocked);
        }

        if (refusal != Refusal.NobodyThere)
        {
            _directory.Set("Person", Email, DirectoryPassword, refusal == Refusal.NoIdentifier ? null : Subject);
        }

        if (refusal == Refusal.TwoPeople)
        {
            _directory.Set("Other", Email, DirectoryPassword, FakeDirectory.SubjectOf(Guid.NewGuid()));
        }

        _permissions.IsUnknown = refusal == Refusal.PermissionsUnknown;

        var result = await SignInAsync(typed);

        Assert.Equal(SignInFlow.GenericError, result.Error?.Message);
        Assert.Single(_directory.Searches);
        var sent = Assert.Single(_directory.Binds);
        Assert.NotEmpty(sent.Password);
        Assert.Equal(refusal == Refusal.WrongPassword, sent.Password == typed);
        Assert.Contains(AuditActions.SignInFailed, _audit.Actions());
        Assert.DoesNotContain(AuditActions.LdapLinked, _audit.Actions());
        AssertTellsNoPassword(typed);
    }

    [Fact]
    public async Task A_linked_person_is_known_by_the_identifier_and_nobody_else_takes_their_address()
    {
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();
        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);

        // Renamed in the directory; their former address goes to a new colleague.
        _directory.Set("Person", "renamed@people.example", DirectoryPassword, Subject);
        _directory.Set("Colleague", Email, "Colleague-Password-5", FakeDirectory.SubjectOf(Guid.NewGuid()));

        Assert.False((await SignInAsync("Colleague-Password-5")).IsSuccess);
        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);
        Assert.Equal(LdapSubject.ObjectGuid, _directory.Searches[^1].Attribute);
    }

    [Fact]
    public async Task An_invited_person_is_activated_by_the_directorys_password()
    {
        await AddDirectoryAsync();
        var id = await CreateAsync(password: null);
        AddPerson();

        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);

        var user = await StoredAsync(id);
        Assert.False(user.AwaitsActivation);
        Assert.True(user.EmailConfirmed);
        Assert.Contains(AuditActions.AccountActivated, _audit.Actions());
    }

    [Fact]
    public async Task An_administrator_of_the_platform_keeps_the_cabinets_password_and_the_directory_never_sees_it()
    {
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();
        _permissions.Granted.Add(Permissions.Administration.AllOrganizations);

        Assert.False((await SignInAsync(DirectoryPassword)).IsSuccess);
        Assert.True((await SignInAsync(OwnPassword)).IsSuccess);

        Assert.DoesNotContain(_directory.Binds, static b => b.Password is OwnPassword or DirectoryPassword);
        Assert.DoesNotContain(AuditActions.LdapLinked, _audit.Actions());
    }

    [Fact]
    public async Task An_account_whose_address_nobody_proved_is_not_given_to_the_directorys_person()
    {
        await AddDirectoryAsync();
        await CreateAsync(isConfirmed: false);
        AddPerson();

        Assert.False((await SignInAsync(DirectoryPassword)).IsSuccess);
        Assert.True((await SignInAsync(OwnPassword)).IsSuccess);
        Assert.DoesNotContain(_directory.Binds, static b => b.Password is OwnPassword or DirectoryPassword);
    }

    [Fact]
    public async Task A_directory_that_does_not_answer_lets_nobody_in_and_uses_up_nobodys_attempts()
    {
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();
        _directory.IsDown = true;
        for (var i = 0; i < 10; i++)
        {
            var refused = await SignInAsync(i % 2 == 0 ? OwnPassword : DirectoryPassword);
            Assert.Equal(DirectorySignIn.UnavailableCode, refused.Error?.Code);
            Assert.Equal(ErrorType.Unavailable, refused.Error?.Type);
        }

        Assert.Empty(_directory.Binds);
        _directory.IsDown = false;
        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);
    }

    [Fact]
    public async Task A_password_that_was_sent_stays_counted_though_the_answer_never_came()
    {
        // Else a guesser who breaks the connection in time would try for ever.
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();
        _directory.IsDownForPasswords = true;
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(DirectorySignIn.UnavailableCode, (await SignInAsync($"Wrong-Password-{i}")).Error?.Code);
        }

        Assert.Equal(4, _directory.Binds.Count(static b => b.Password.StartsWith("Wrong-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Parallel_guesses_from_everywhere_reach_the_directory_no_more_often_than_the_limit()
    {
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();

        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => SignInAsync($"Wrong-Password-{i}")));

        Assert.All(results, static r => Assert.Equal(SignInFlow.GenericError, r.Error?.Message));
        Assert.Equal(4, _directory.Binds.Count(static b => b.Password.StartsWith("Wrong-", StringComparison.Ordinal)));
        Assert.Equal(12, _directory.Binds.Count);

        // Locked for browsers the account does not know: even the right password is not sent.
        Assert.False((await SignInAsync(DirectoryPassword)).IsSuccess);
        Assert.DoesNotContain(_directory.Binds, static b => b.Password == DirectoryPassword);

        // One try after every lock, so a locked account of the directory stays out of reach.
        _clock.Advance(TimeSpan.FromMinutes(31));
        await Task.WhenAll(Enumerable.Range(20, 5).Select(i => SignInAsync($"Wrong-Password-{i}")));
        Assert.Equal(5, _directory.Binds.Count(static b => b.Password.StartsWith("Wrong-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task One_source_waits_after_five_failures()
    {
        await AddDirectoryAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(SignInFlow.GenericError, (await SignInAsync("Wrong-Password-1", from: "203.0.113.7")).Error?.Message);
        }

        Assert.Equal(ErrorType.TooManyRequests, (await SignInAsync("Wrong-Password-1", from: "203.0.113.7")).Error?.Type);
        Assert.Equal(5, _directory.Searches.Count);
    }

    [Fact]
    public async Task Only_the_domains_of_an_enabled_directory_are_asked_about()
    {
        await AddDirectoryAsync(isEnabled: false);
        await CreateAsync();
        await CreateAsync("person@elsewhere.example");
        AddPerson();

        Assert.True((await SignInAsync(OwnPassword)).IsSuccess);
        Assert.True((await SignInAsync(OwnPassword, "person@elsewhere.example")).IsSuccess);
        Assert.False((await SignInAsync(OwnPassword, "person@sub.people.example")).IsSuccess);
        Assert.Empty(_directory.Searches);
        Assert.Empty(_directory.Binds);
    }

    [Fact]
    public async Task A_provider_opens_nothing_once_the_address_left_its_domains()
    {
        // Review R1-E01: the link of a provider outlived the change of the address to a domain the provider does not vouch for.
        var id = await CreateAsync();
        var provider = new IdentityProvider("Провайдер", "https://login.people.example", "cabinet", ["people.example"], isEnabled: true);
        await using (var scope = _services.CreateAsyncScope())
        {
            provider.SetSecret(scope.ServiceProvider.GetRequiredService<SsoSecrets>().Protect(provider, "a-client-secret"));
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            db.Add(provider);
            await db.SaveChangesAsync(Token);
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            var linked = await scope.ServiceProvider.GetRequiredService<SsoAccounts>().FindAsync(provider, new SsoIdentity("subject-1", Email), Token);
            Assert.Equal(id, linked.User?.Id);
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            const string moved = "person@elsewhere.example";
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == id, Token);
            user.RewriteEmail(moved, scope.ServiceProvider.GetRequiredService<UserManager<User>>().NormalizeEmail(moved)!);
            await db.SaveChangesAsync(Token);
        }

        await using (var scope = _services.CreateAsyncScope())
        {
            var former = await scope.ServiceProvider.GetRequiredService<SsoAccounts>().FindAsync(provider, new SsoIdentity("subject-1", Email), Token);
            Assert.Null(former.User);
        }
    }

    [Fact]
    public async Task An_organization_that_does_not_answer_uses_up_nobodys_attempts()
    {
        // Review R1-E02: a password that was compared with nothing was counted as a wrong one.
        await AddDirectoryAsync();
        await CreateAsync();
        AddPerson();
        _permissions.IsUnknown = true;
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(SignInFlow.GenericError, (await SignInAsync(DirectoryPassword)).Error?.Message);
        }

        Assert.DoesNotContain(_directory.Binds, static b => b.Password == DirectoryPassword);
        _permissions.IsUnknown = false;
        Assert.True((await SignInAsync(DirectoryPassword)).IsSuccess);
    }

    /// <summary>
    /// Checks that neither the trail nor the log holds a password.
    /// </summary>
    /// <param name="typed">The typed password.</param>
    private void AssertTellsNoPassword(string typed)
    {
        string[] secrets = [typed, FakeDirectory.ServicePassword];
        var told = string.Join('\n', _audit.Entries.Select(static e => e.Details).Concat(_log.Messages));
        Assert.All(secrets.Where(static s => s.Length > 0), secret => Assert.DoesNotContain(secret, told, StringComparison.Ordinal));
    }

    /// <summary>
    /// Puts the person into the directory.
    /// </summary>
    private void AddPerson() => _directory.Set("Person", Email, DirectoryPassword, Subject);

    /// <summary>
    /// Sets the directory up.
    /// </summary>
    /// <param name="isEnabled">Whether people sign in with it.</param>
    /// <returns>A task.</returns>
    private async Task AddDirectoryAsync(bool isEnabled = true)
    {
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var provider = new IdentityProvider(
            "Каталог",
            FakeDirectory.Address,
            FakeDirectory.ServiceDn,
            ["people.example"],
            isEnabled,
            new DirectorySettings(FakeDirectory.BaseDn, DirectoryMailAttribute.Mail));
        provider.SetSecret(scope.ServiceProvider.GetRequiredService<SsoSecrets>().Protect(provider, FakeDirectory.ServicePassword));
        db.Add(provider);
        await db.SaveChangesAsync(Token);
    }

    /// <summary>
    /// Creates an account.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="password">The cabinet's password (null: the account awaits its activation).</param>
    /// <param name="isConfirmed">Whether its owner proved the address.</param>
    /// <param name="isActive">Whether it is active.</param>
    /// <returns>The account.</returns>
    private async Task<Guid> CreateAsync(string email = Email, string? password = OwnPassword, bool isConfirmed = true, bool isActive = true)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = new User(email, "Тест", "Особа", null) { EmailConfirmed = isConfirmed && password is not null };
        user.SetActive(isActive);
        Assert.True((password is null ? await users.CreateAsync(user) : await users.CreateAsync(user, password)).Succeeded);
        return user.Id;
    }

    /// <summary>
    /// Tries to sign in with a browser nobody knows.
    /// </summary>
    /// <param name="password">The typed password.</param>
    /// <param name="email">The typed address.</param>
    /// <param name="from">The client's address (null: one nobody used yet).</param>
    /// <returns>The answer.</returns>
    private async Task<Result<LoginResponseDto>> SignInAsync(string password, string email = Email, string? from = null)
    {
        var address = from ?? $"198.51.100.{Interlocked.Increment(ref _lastAddress)}";
        await using var scope = _services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = "POST";
        context.SetEndpoint(new Endpoint(null, EndpointMetadataCollection.Empty, "tests"));
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        return await scope.ServiceProvider.GetRequiredService<SignInHandler>().HandleAsync(new SignInCommand(email, password, RememberMe: false), Token);
    }

    /// <summary>
    /// Reads the account.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The stored account.</returns>
    private async Task<User> StoredAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id, Token);
    }

    /// <summary>
    /// Reads the link of an account.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The person's identifier in the directory.</returns>
    private async Task<string> SubjectAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().UserLogins.AsNoTracking().Where(l => l.UserId == id).Select(static l => l.ProviderKey).SingleAsync(Token);
    }

    /// <summary>
    /// The permissions of every account.
    /// </summary>
    private sealed class StubPermissions : IAccountPermissions
    {
        /// <summary>Gets what everybody holds.</summary>
        public HashSet<string> Granted { get; } = [];

        /// <summary>Gets or sets a value indicating whether an organization does not answer.</summary>
        public bool IsUnknown { get; set; }

        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
            => IsUnknown ? throw new OrganizationUnavailableException() : Task.FromResult<IReadOnlySet<string>>(Granted);
    }
}
