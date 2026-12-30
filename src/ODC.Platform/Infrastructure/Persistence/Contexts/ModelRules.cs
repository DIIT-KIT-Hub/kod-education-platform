using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Modules;
using ODC.Platform.Shared.Domain.Media;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// The rules both databases share: configurations by placement, enums as readable strings, keys assigned by the domain,
/// and transactions under the execution strategy.
/// </summary>
public static class ModelRules
{
    /// <summary>
    /// The assembly of the migrations: the host's, since the model is whole only once the host composed the modules.
    /// </summary>
    public const string MigrationsAssembly = "ODC.Web";

    /// <summary>
    /// Applies the configurations of the entities placed in a database (<see cref="DataPlacement"/>).
    /// </summary>
    /// <param name="builder">The model builder.</param>
    /// <param name="entities">The entities of the database.</param>
    public static void ApplyConfigurations(ModelBuilder builder, IReadOnlySet<Type> entities)
    {
        builder.HasPostgresExtension("citext");

        // Trigram indexes: a search by a part of a text (ILIKE '%…%', SearchPattern) reads an index, not the table.
        builder.HasPostgresExtension("pg_trgm");

        // Only the assemblies holding a configuration of this database: EF Core warns about every scan that applies none.
        foreach (var assembly in ModuleCatalog.Assemblies.Where(a => a.GetTypes().Any(t => Applies(t, entities))))
        {
            builder.ApplyConfigurationsFromAssembly(assembly, type => DataPlacement.Configures(type, entities));
        }
    }

    /// <summary>
    /// Marks the <c>Id</c> of the given entities as assigned by the domain (UUID v7): new entities reachable through
    /// navigations must be inserted, not updated.
    /// </summary>
    /// <param name="builder">The model builder.</param>
    /// <param name="alsoAssigned">Entities outside <see cref="Entity"/> whose keys the domain assigns.</param>
    public static void KeysAssignedByDomain(ModelBuilder builder, params Type[] alsoAssigned)
    {
        foreach (var entityType in builder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType) || alsoAssigned.Contains(t.ClrType)))
        {
            builder.Entity(entityType.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();
        }
    }

    /// <summary>
    /// Stores enums as readable strings: the platform's and those of the modules (<see cref="ModuleData.Conventions"/>),
    /// and lets the database hold the values the model declares (<see cref="ValueChecksConvention"/>).
    /// </summary>
    /// <param name="configurationBuilder">The conventions.</param>
    public static void EnumsAsStrings(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<MediaPurpose>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<StorageArea>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<AuditCheckpointKind>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<JobDirection>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<JobLane>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<JobState>().HaveConversion<string>().HaveMaxLength(24);
        configurationBuilder.Properties<DeviceKeyAlgorithm>().HaveConversion<string>().HaveMaxLength(16);
        foreach (var module in ModuleCatalog.All)
        {
            module.Data.Conventions?.Invoke(configurationBuilder);
        }

        configurationBuilder.Conventions.Add(static _ => new ValueChecksConvention());
    }

    /// <summary>
    /// Marks a queue's table (rows added, changed once or twice, then deleted): autovacuum visits it after 2 % of its rows
    /// changed instead of PostgreSQL's 20 %, so the dead rows a busy queue leaves behind do not pile up between visits
    /// and its indexes stay small.
    /// </summary>
    /// <typeparam name="T">The entity.</typeparam>
    /// <param name="builder">The entity's builder.</param>
    public static void AsQueue<T>(EntityTypeBuilder<T> builder)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.HasStorageParameter("autovacuum_vacuum_scale_factor", 0.02);
        builder.HasStorageParameter("autovacuum_analyze_scale_factor", 0.02);
    }

    /// <summary>
    /// Marks a table whose rows are changed often in columns no index holds (a chat's last number, a member's last read
    /// message, a session's generation): pages are filled only to <paramref name="fillfactor"/> percent, so the new
    /// version of a row fits on its page and PostgreSQL updates it in place (a HOT update: no index entry is written).
    /// </summary>
    /// <typeparam name="T">The entity.</typeparam>
    /// <param name="builder">The entity's builder.</param>
    /// <param name="fillfactor">The percentage of a page filled by inserts.</param>
    public static void UpdatedInPlace<T>(EntityTypeBuilder<T> builder, int fillfactor = 85)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.HasStorageParameter("fillfactor", fillfactor);
    }

    /// <summary>
    /// Runs a read of several statements (the parts of a split query) in one repeatable-read transaction, so they all see
    /// the same committed state and an object graph read in parts is whole. Inside a transaction already open the read
    /// runs as part of it.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="context">The context.</param>
    /// <param name="read">The read to run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the read.</returns>
    public static Task<T> InSnapshotAsync<T>(DbContext context, Func<CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(read);
        if (context.Database.CurrentTransaction is not null)
        {
            return read(cancellationToken);
        }

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            (Context: context, Read: read),
            static async (_, state, ct) =>
            {
                await using var transaction = await state.Context.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
                var result = await state.Read(ct);
                await transaction.CommitAsync(ct);
                return result;
            },
            verifySucceeded: null,
            cancellationToken);
    }

    /// <summary>
    /// Runs an operation inside a database transaction using the configured execution strategy.
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="context">The context.</param>
    /// <param name="operation">The operation to run.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The operation result.</returns>
    public static Task<T> InTransactionAsync<T>(DbContext context, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(operation);

        var strategy = context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            (Context: context, Operation: operation),
            static async (_, state, ct) =>
            {
                await using var transaction = await state.Context.Database.BeginTransactionAsync(ct);
                var result = await state.Operation(ct);
                await transaction.CommitAsync(ct);
                return result;
            },
            verifySucceeded: null,
            cancellationToken);
    }

    /// <summary>
    /// Runs an operation that creates something inside a database transaction. The answer to a <c>COMMIT</c> may be lost with
    /// the connection although the database committed, and the execution strategy then runs the operation again: first it is
    /// asked whether the time before was saved after all, so nothing is created twice (review R9-E09).
    /// </summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="context">The context.</param>
    /// <param name="operation">The operation to run.</param>
    /// <param name="wasSaved">Whether the database holds what a run of the operation answered (never of a refusal).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result of the run that was saved.</returns>
    public static Task<T> InTransactionAsync<T>(
        DbContext context,
        Func<CancellationToken, Task<T>> operation,
        Func<T, CancellationToken, Task<bool>> wasSaved,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(wasSaved);
        var isCommitting = false;
        T result = default!;
        return InTransactionAsync(
            context,
            async ct =>
            {
                if (isCommitting && await wasSaved(result, ct))
                {
                    return result;
                }

                isCommitting = false;
                result = await operation(ct);
                isCommitting = true;
                return result;
            },
            cancellationToken);
    }

    /// <summary>
    /// Whether a type is a configuration EF Core would apply to a database: a concrete class that configures only its
    /// entities.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="entities">The entities of the database.</param>
    /// <returns>Whether it is.</returns>
    private static bool Applies(Type type, IReadOnlySet<Type> entities)
        => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } && DataPlacement.Configures(type, entities);
}
