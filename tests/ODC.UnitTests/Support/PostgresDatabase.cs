using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.UnitTests.Support;

/// <summary>
/// The PostgreSQL databases of one test class (<c>IClassFixture&lt;PostgresDatabase&gt;</c>): a master database and an
/// organizations' database lent by <see cref="PostgresServer"/> for the class's run and given back afterwards, so classes
/// run in parallel, each on a pair of its own. Without a configured server the tests skip (and fail on the build server).
/// </summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    /// <summary>
    /// The pair of the class, or null when no server is configured.
    /// </summary>
    private PostgresServer.Lease? _lease;

    /// <summary>
    /// Gets the options of a context on the master test database.
    /// </summary>
    public DbContextOptions<MasterDbContext> MasterOptions => Lease.MasterOptions;

    /// <summary>
    /// Gets the options of a context on the organizations' test database.
    /// </summary>
    public DbContextOptions<OrganizationDbContext> OrganizationOptions => Lease.OrganizationOptions;

    /// <summary>
    /// Gets the pair of the class (the test skips without a server).
    /// </summary>
    private PostgresServer.Lease Lease
    {
        get
        {
            RequireServer();
            return _lease!;
        }
    }

    /// <summary>
    /// Points the options of a master context (a service collection's <c>AddDbContext</c>) at the master test database.
    /// </summary>
    /// <param name="builder">The options.</param>
    /// <returns>The options, for chaining.</returns>
    public DbContextOptionsBuilder UseMaster(DbContextOptionsBuilder builder)
        => builder.UseNpgsql(Lease.MasterConnectionString).UseSnakeCaseNamingConvention();

    /// <summary>
    /// Skips the current test when no PostgreSQL server is configured.
    /// </summary>
    public void RequireServer()
        => Required.SkipWhen(_lease is null, "No PostgreSQL server: set ODC_TEST_DATABASE or the user secrets of ODC.Web.");

    /// <summary>
    /// Empties every table of both databases (each test starts from clean databases).
    /// </summary>
    public void Reset()
    {
        var lease = Lease;
        using (var master = new MasterDbContext(lease.MasterOptions))
        {
            master.Database.ExecuteSqlRaw(lease.MasterReset);
        }

        using var organization = new OrganizationDbContext(lease.OrganizationOptions);
        organization.Database.ExecuteSqlRaw(lease.OrganizationReset);
    }

    /// <inheritdoc />
    public async ValueTask InitializeAsync() => _lease = await PostgresServer.RentAsync(TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        if (_lease is not null)
        {
            PostgresServer.Return(_lease);
            _lease = null;
        }

        return ValueTask.CompletedTask;
    }
}
