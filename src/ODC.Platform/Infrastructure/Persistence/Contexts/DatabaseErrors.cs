using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Tells the database errors that a concurrent request causes and that a retry resolves.
/// </summary>
public static class DatabaseErrors
{
    /// <summary>
    /// Whether a save failed because another request already wrote the same unique key (PostgreSQL 23505).
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> for a unique violation.</returns>
    public static bool IsUniqueViolation(DbUpdateException exception)
        => exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    /// <summary>
    /// Whether a save failed on a particular unique index or constraint.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="constraint">The name of the index or constraint.</param>
    /// <returns><see langword="true"/> for a unique violation of that index.</returns>
    public static bool IsUniqueViolation(DbUpdateException exception, string constraint)
        => exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            && string.Equals(postgres.ConstraintName, constraint, StringComparison.Ordinal);

    /// <summary>
    /// Whether a bulk statement (<c>ExecuteUpdate</c>, which reports the provider's error itself rather than a
    /// <see cref="DbUpdateException"/>) or a save failed on a particular unique index or constraint.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <param name="constraint">The name of the index or constraint.</param>
    /// <returns><see langword="true"/> for a unique violation of that index.</returns>
    public static bool ViolatesUniqueIndex(Exception exception, string constraint)
        => (exception as PostgresException ?? exception?.InnerException as PostgresException) is { SqlState: PostgresErrorCodes.UniqueViolation } postgres
            && string.Equals(postgres.ConstraintName, constraint, StringComparison.Ordinal);

    /// <summary>
    /// Whether a save failed because a row it points at is gone (PostgreSQL 23503): another request deleted it meanwhile.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> for a foreign key violation.</returns>
    public static bool IsForeignKeyViolation(DbUpdateException exception)
        => exception?.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };

    /// <summary>
    /// Whether a save raced another request: the same unique key written, or a row to change or delete already gone.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when reading again and retrying resolves it.</returns>
    public static bool IsRace(DbUpdateException exception)
        => exception is DbUpdateConcurrencyException || IsUniqueViolation(exception);
}
