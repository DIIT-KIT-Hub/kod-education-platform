using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Shared.Errors;

/// <summary>
/// Converts domain and persistence exceptions into <see cref="Error"/> values.
/// </summary>
public static class DomainErrors
{
    /// <summary>
    /// Whether a save failed because another request already wrote the same unique key: answered 409
    /// <c>duplicate</c> (<see cref="Error.Duplicate"/>) instead of an internal error.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> for a unique violation.</returns>
    public static bool IsDuplicate(DbUpdateException exception) => DatabaseErrors.IsUniqueViolation(exception);

    /// <summary>
    /// Runs a mutation and maps expected exceptions to failed results.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation result or a mapped error.</returns>
    public static async Task<Result<T>> RunGuardedAsync<T>(Func<Task<Result<T>>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        try
        {
            return await operation();
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Concurrency();
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception))
        {
            return Error.Duplicate();
        }
    }

    /// <summary>
    /// Runs a mutation without a value and maps expected exceptions to failed results.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>The operation result or a mapped error.</returns>
    public static async Task<Result> RunGuardedAsync(Func<Task<Result>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        try
        {
            return await operation();
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Error.Concurrency();
        }
        catch (DbUpdateException exception) when (IsDuplicate(exception))
        {
            return Error.Duplicate();
        }
    }
}
