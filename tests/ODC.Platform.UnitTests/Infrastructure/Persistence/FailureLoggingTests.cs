using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.UnitTests.Infrastructure.Persistence;

/// <summary>
/// What the log says of a failure of the database: a race a unique index decided is no error, everything else is.
/// </summary>
public sealed class FailureLoggingTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// What Entity Framework Core and the cabinet wrote.
    /// </summary>
    private readonly RecordingLoggers _logs = new();

    /// <summary>
    /// The options of the master, logged as in the cabinet.
    /// </summary>
    private readonly DbContextOptions<MasterDbContext> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="FailureLoggingTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public FailureLoggingTests(PostgresDatabase database)
    {
        database.Reset();
        var builder = new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions);
        _ = builder.UseLoggerFactory(_logs).UseFailureLog(_logs);
        _options = builder.Options;
    }

    /// <inheritdoc />
    public void Dispose() => _logs.Dispose();

    [Fact]
    public async Task A_race_on_a_unique_index_is_told_by_the_name_of_the_index_and_is_no_error()
    {
        await using var db = new MasterDbContext(_options);
        db.Roles.Add(new Role("first", "Одна назва", null, isSystem: false));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        db.Roles.Add(new Role("second", "Одна назва", null, isSystem: false));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.True(DatabaseErrors.IsUniqueViolation(exception, Role.NameIndex));
        Assert.DoesNotContain(_logs.Entries, static e => e.Level >= LogLevel.Warning);
        Assert.Single(_logs.Entries, static e => e.Level == LogLevel.Information && e.Message.Contains(Role.NameIndex, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Any_other_failed_save_is_an_error_with_its_exception()
    {
        await using var db = new MasterDbContext(_options);
        db.Memberships.Add(new Membership(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UnixEpoch));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));

        Assert.True(DatabaseErrors.IsForeignKeyViolation(exception));
        Assert.Single(_logs.Entries, e => e.Level == LogLevel.Error && ReferenceEquals(e.Exception, exception));
    }

    [Fact]
    public async Task A_failed_command_is_an_error_with_its_statement()
    {
        await using var db = new MasterDbContext(_options);

        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"DELETE FROM no_such_table", TestContext.Current.CancellationToken));

        var error = Assert.Single(_logs.Entries, static e => e.Level == LogLevel.Error);
        Assert.Contains(PostgresErrorCodes.UndefinedTable, error.Message, StringComparison.Ordinal);
        Assert.Contains("no_such_table", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Keeps what every logger writes.
    /// </summary>
    private sealed class RecordingLoggers : ILoggerFactory, ILogger
    {
        /// <summary>
        /// Gets the entries.
        /// </summary>
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => this;

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception), exception));
    }
}
