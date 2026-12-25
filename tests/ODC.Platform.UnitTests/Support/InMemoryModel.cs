using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NpgsqlTypes;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The model of an organization's database without what only PostgreSQL knows (the search vector of the documents' texts), for
/// the few tests that keep organizations in memory: that provider refuses a model with a type it cannot store.
/// </summary>
/// <param name="dependencies">What the base class needs.</param>
public sealed class InMemoryModel(ModelCustomizerDependencies dependencies) : ModelCustomizer(dependencies)
{
    /// <inheritdoc />
    public override void Customize(ModelBuilder modelBuilder, DbContext context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        base.Customize(modelBuilder, context);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties().Where(static p => p.ClrType == typeof(NpgsqlTsVector)).ToList())
            {
                foreach (var index in property.GetContainingIndexes().ToList())
                {
                    _ = entity.RemoveIndex(index);
                }

                _ = entity.RemoveProperty(property);
            }
        }
    }
}
