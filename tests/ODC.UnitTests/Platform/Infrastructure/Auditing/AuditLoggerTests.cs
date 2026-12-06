using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Identity;

namespace ODC.UnitTests.Platform.Infrastructure.Auditing;

/// <summary>
/// The audit log writer: who acted, from where and when; <c>Add</c> joins the next save of either database (the change
/// it describes), <c>WriteAsync</c> saves to the master database at once (sign-in events that happen without a signed-in
/// user).
/// </summary>
public sealed class AuditLoggerTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The time of the events.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 8, 30, 0, TimeSpan.Zero);

    /// <summary>
    /// The entries waiting for the next save.
    /// </summary>
    private readonly PendingAudit _pending = new();

    /// <summary>
    /// The master database.
    /// </summary>
    private readonly MasterDbContext _db;

    /// <summary>
    /// The organizations' database.
    /// </summary>
    private readonly OrganizationDbContext _organization;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditLoggerTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public AuditLoggerTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _db = new(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(new PendingAuditInterceptor(_pending, new OrganizationContext(), Scopes, new Actor(null, null, null), TimeProvider.System)).Options);
        _organization = new(new DbContextOptionsBuilder<OrganizationDbContext>(database.OrganizationOptions).AddInterceptors(new PendingAuditInterceptor(_pending, new OrganizationContext(), Scopes, new Actor(null, null, null), TimeProvider.System)).Options);
    }

    /// <summary>
    /// Gets a scope factory with no services (the platform copy of an audit entry is not needed here).
    /// </summary>
    private static IServiceScopeFactory Scopes { get; } = new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _organization.Dispose();
    }

    [Fact]
    public async Task An_added_entry_names_the_current_user_and_address_and_is_saved_with_the_request()
    {
        var userId = Guid.NewGuid();
        var logger = new AuditLogger(_db, _pending, new Actor(userId, "Петренко Іван", "203.0.113.7"), new Clock());

        logger.Add("document.created", "Document", "42", "Наказ № 1");

        Assert.Empty(await _db.AuditEntries.ToListAsync(Token));
        await _db.SaveChangesAsync(Token);
        var entry = Assert.Single(await _db.AuditEntries.ToListAsync(Token));
        Assert.Equal(Now, entry.OccurredAt);
        Assert.Equal("document.created", entry.Action);
        Assert.Equal(userId, entry.UserId);
        Assert.Equal("Петренко Іван", entry.UserName);
        Assert.Equal("Document", entry.EntityType);
        Assert.Equal("42", entry.EntityId);
        Assert.Equal("Наказ № 1", entry.Details);
        Assert.Equal("203.0.113.7", entry.IpAddress);
    }

    [Fact]
    public async Task An_added_entry_is_saved_by_the_database_that_saves_the_change()
    {
        var logger = new AuditLogger(_db, _pending, new Actor(Guid.NewGuid(), "Петренко Іван", "203.0.113.7"), new Clock());

        logger.Add("document.created", "Document", "42", "Наказ № 1");
        await _organization.SaveChangesAsync(Token);
        await _db.SaveChangesAsync(Token);

        Assert.Equal("document.created", Assert.Single(await _organization.AuditEntries.ToListAsync(Token)).Action);
        Assert.Empty(await _db.AuditEntries.ToListAsync(Token));
    }

    [Fact]
    public async Task An_entry_of_a_named_trail_waits_for_the_save_of_its_database()
    {
        var logger = new AuditLogger(_db, _pending, new Actor(Guid.NewGuid(), "Петренко Іван", "203.0.113.7"), new Clock());

        // The account is saved in the master database first, yet the change is the organization's (and the other way round).
        logger.Add("user.updated", "User", "7", "Змінено", AuditTrail.Organization);
        logger.Add("organization.created", "Organization", "8", "Створено", AuditTrail.Platform);
        await _db.SaveChangesAsync(Token);
        await _organization.SaveChangesAsync(Token);

        Assert.Equal("organization.created", Assert.Single(await _db.AuditEntries.ToListAsync(Token)).Action);
        Assert.Equal("user.updated", Assert.Single(await _organization.AuditEntries.ToListAsync(Token)).Action);
    }

    [Fact]
    public async Task An_entry_without_a_signed_in_user_keeps_only_the_address()
    {
        var logger = new AuditLogger(_db, _pending, new Actor(null, null, "198.51.100.1"), new Clock());

        logger.Add("auth.activation-failed");
        await _db.SaveChangesAsync(Token);

        var entry = Assert.Single(await _db.AuditEntries.ToListAsync(Token));
        Assert.Null(entry.UserId);
        Assert.Null(entry.UserName);
        Assert.Null(entry.EntityType);
        Assert.Equal("198.51.100.1", entry.IpAddress);
    }

    [Fact]
    public async Task A_written_entry_is_saved_at_once_for_the_named_user()
    {
        var userId = Guid.NewGuid();
        var logger = new AuditLogger(_db, _pending, new Actor(null, null, "192.0.2.10"), new Clock());

        await logger.WriteAsync("auth.sign-in", userId, "user@example.com", "Пароль і код", Token);

        var entry = Assert.Single(await _db.AuditEntries.ToListAsync(Token));
        Assert.Equal(userId, entry.UserId);
        Assert.Equal("user@example.com", entry.UserName);
        Assert.Equal(userId.ToString(), entry.EntityId);
        Assert.Equal("Пароль і код", entry.Details);
        Assert.Equal("192.0.2.10", entry.IpAddress);
    }

    [Fact]
    public async Task A_written_entry_for_an_unknown_account_has_no_user()
    {
        var logger = new AuditLogger(_db, _pending, new Actor(null, null, null), new Clock());

        await logger.WriteAsync("auth.sign-in-failed", null, "nobody@example.com", null, Token);

        var entry = Assert.Single(await _db.AuditEntries.ToListAsync(Token));
        Assert.Null(entry.UserId);
        Assert.Null(entry.EntityId);
        Assert.Equal("nobody@example.com", entry.UserName);
    }

    /// <summary>
    /// The user of the request.
    /// </summary>
    /// <param name="id">The user id.</param>
    /// <param name="name">The display name.</param>
    /// <param name="address">The IP address.</param>
    private sealed class Actor(Guid? id, string? name, string? address) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => id is not null;

        /// <inheritdoc />
        public Guid? Id => id;

        /// <inheritdoc />
        public string? DisplayName => name;

        /// <inheritdoc />
        public string? IpAddress => address;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }

    /// <summary>
    /// A clock that stands at <see cref="Now"/>.
    /// </summary>
    private sealed class Clock : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
