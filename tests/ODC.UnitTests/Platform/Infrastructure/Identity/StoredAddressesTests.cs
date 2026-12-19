using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;

namespace ODC.UnitTests.Platform.Infrastructure.Identity;

/// <summary>
/// One rule of addresses for every lookup (review R1-Z04 = R4-Z02): the normalizer Identity finds accounts by knows the
/// domain of another script, and the start rewrites the addresses accounts kept before the rule.
/// </summary>
public sealed class StoredAddressesTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The messages of the step.
    /// </summary>
    private readonly RecordingLogger<StoredAddresses> _log = new();

    /// <summary>
    /// The services.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The organizations' database (the members' copies of the accounts).
    /// </summary>
    private readonly OrganizationDbContext _organization;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoredAddressesTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public StoredAddressesTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _organization = new OrganizationDbContext(database.OrganizationOptions);
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICurrentUser, Nobody>();
        services.AddScoped<PendingAudit>();
        services.AddScoped<OrganizationContext>();
        services.AddScoped<PendingAuditInterceptor>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddDbContext<MasterDbContext>((provider, options) => database.UseMaster(options).AddInterceptors(
            provider.GetRequiredService<PendingAuditInterceptor>(),
            new MemberSync((profiles, cancellationToken) => MemberSync.CopyAsync(_organization, profiles, cancellationToken), static _ => { })));
        _services = services.BuildServiceProvider();
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _organization.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Theory]
    [InlineData("ivan@пошта.укр", "IVAN@XN--80A1ACN3A.XN--J1AMH")]
    [InlineData(" Ivan@ПОШТА.укр ", "IVAN@XN--80A1ACN3A.XN--J1AMH")]
    [InlineData("ivan@xn--80a1acn3a.xn--j1amh", "IVAN@XN--80A1ACN3A.XN--J1AMH")]
    [InlineData("Ivan@Example.com", "IVAN@EXAMPLE.COM")]
    [InlineData("Kate@example.com", "KATE@EXAMPLE.COM")]
    [InlineData("іван@example.com", "ІВАН@EXAMPLE.COM")]
    [InlineData("not an address", "NOT AN ADDRESS")]
    [InlineData(null, null)]
    public void Every_spelling_of_one_address_gives_one_key(string? typed, string? key)
    {
        // What the cabinet's rule refuses (a mailbox outside ASCII) is normalized as Identity does.
        var normalizer = new EmailLookupNormalizer();

        Assert.Equal(key, normalizer.NormalizeEmail(typed));
        Assert.Equal(key, normalizer.NormalizeName(typed));
    }

    [Fact]
    public async Task The_start_rewrites_the_domain_of_an_old_address_once_and_keeps_everything_else()
    {
        var old = await StoreAsync("ivan@пошта.укр", confirmed: true);
        var ordinary = await StoreAsync("olena@example.com", confirmed: false);

        Assert.Equal((1, 0), await Step().NormalizeAsync(Token));

        var user = await ReadAsync(old.Id);
        Assert.Equal(("ivan@xn--80a1acn3a.xn--j1amh", "ivan@xn--80a1acn3a.xn--j1amh"), (user.Email, user.UserName));
        Assert.Equal(("IVAN@XN--80A1ACN3A.XN--J1AMH", "IVAN@XN--80A1ACN3A.XN--J1AMH"), (user.NormalizedEmail, user.NormalizedUserName));
        Assert.True(user.EmailConfirmed);
        Assert.Equal(old.SecurityStamp, user.SecurityStamp);
        Assert.NotEqual(old.ConcurrencyStamp, user.ConcurrencyStamp);
        Assert.Equal(ordinary.ConcurrencyStamp, (await ReadAsync(ordinary.Id)).ConcurrencyStamp);

        // The organization's copy follows, and the change is audited without the address in its details.
        Assert.Equal("ivan@xn--80a1acn3a.xn--j1amh", (await _organization.Members.AsNoTracking().SingleAsync(m => m.Id == old.Id, Token)).Email);
        var entry = Assert.Single(await EntriesAsync());
        Assert.Equal((AuditActions.UserUpdated, old.Id.ToString()), (entry.Action, entry.EntityId));
        Assert.DoesNotContain("@", entry.Details, StringComparison.Ordinal);
        Assert.Contains("1 account(s)", Assert.Single(_log.Messages), StringComparison.Ordinal);

        // The next start finds nothing to do.
        Assert.Equal((0, 0), await Step().NormalizeAsync(Token));
        Assert.Single(await EntriesAsync());
        Assert.Single(_log.Messages);
    }

    [Fact]
    public async Task An_address_that_cannot_be_rewritten_is_left_counted_and_never_named()
    {
        // A mailbox outside ASCII; an address another account has in its ASCII form; two old spellings of one address.
        var foreign = await StoreAsync("іван@example.com", confirmed: false);
        var taken = await StoreAsync("olena@пошта.укр", confirmed: false);
        var holder = await StoreAsync("olena@xn--80a1acn3a.xn--j1amh", confirmed: true);
        var first = await StoreAsync("petro@пошта.укр", confirmed: false);
        var second = await StoreAsync("petro@ПОШТА.УКР", confirmed: false, key: "PETRO@SECOND");
        var fine = await StoreAsync("maria@пошта.укр", confirmed: false);

        Assert.Equal((1, 4), await Step().NormalizeAsync(Token));

        foreach (var left in new[] { foreign, taken, holder, first, second })
        {
            var user = await ReadAsync(left.Id);
            Assert.Equal((left.Email, left.NormalizedEmail, left.ConcurrencyStamp), (user.Email, user.NormalizedEmail, user.ConcurrencyStamp));
        }

        Assert.Equal("maria@xn--80a1acn3a.xn--j1amh", (await ReadAsync(fine.Id)).Email);
        var warning = Assert.Single(_log.Messages, static m => m.Contains("could not be rewritten", StringComparison.Ordinal));
        Assert.Contains("4 account(s)", warning, StringComparison.Ordinal);
        Assert.DoesNotContain(_log.Messages, static m => m.Contains('@', StringComparison.Ordinal));

        // Review round 10: the warning says what such an account cannot do until its address is changed (the next test).
        Assert.Contains("cannot sign in", warning, StringComparison.Ordinal);
        Assert.Contains("cannot be blocked", warning, StringComparison.Ordinal);
        Assert.Contains("change its address first", warning, StringComparison.Ordinal);
    }

    /// <summary>
    /// The step of the start.
    /// </summary>
    /// <returns>The step.</returns>
    private StoredAddresses Step() => new(_services.GetRequiredService<IServiceScopeFactory>(), new EmailLookupNormalizer(), _log);

    /// <summary>
    /// Stores an account with the address as an earlier version kept it, and its copy in the organization.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <param name="confirmed">Whether the address is proven.</param>
    /// <param name="key">The keys Identity finds it by (what its own normalizer made, by default).</param>
    /// <returns>The account.</returns>
    private async Task<User> StoreAsync(string email, bool confirmed, string? key = null)
    {
        var normalized = key ?? new UpperInvariantLookupNormalizer().NormalizeEmail(email);
        var user = new User(email, "Тест", "Людина", null)
        {
            NormalizedEmail = normalized,
            NormalizedUserName = normalized,
            EmailConfirmed = confirmed,
            SecurityStamp = Guid.NewGuid().ToString(),
        };
        _organization.Members.Add(new Member(MemberProfile.Of(user)));
        await _organization.SaveChangesAsync(Token);
        _organization.ChangeTracker.Clear();
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        master.Users.Add(user);
        await master.SaveChangesAsync(Token);
        _organization.ChangeTracker.Clear();
        return user;
    }

    /// <summary>
    /// Reads an account as it is stored.
    /// </summary>
    /// <param name="id">The account's identifier.</param>
    /// <returns>The account.</returns>
    private async Task<User> ReadAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == id, Token);
    }

    /// <summary>
    /// Reads the platform's audit trail.
    /// </summary>
    /// <returns>The entries.</returns>
    private async Task<List<AuditEntry>> EntriesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().AuditEntries.AsNoTracking().ToListAsync(Token);
    }

    /// <summary>
    /// The start: no signed-in person.
    /// </summary>
    private sealed class Nobody : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => false;

        /// <inheritdoc />
        public Guid? Id => null;

        /// <inheritdoc />
        public string? DisplayName => null;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
