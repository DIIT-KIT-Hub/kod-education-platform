using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace ODC.Platform.Infrastructure.Persistence.Contexts;

/// <summary>
/// Lets the database hold the values the model declares, not only the code: every column of an enum accepts only the
/// enum's values (<c>ck_&lt;table&gt;_&lt;column&gt;</c>: the names of an enum stored as text, the numbers of one stored as
/// an integer), and every <c>citext</c> column with a maximum length keeps it (<c>ck_&lt;table&gt;_&lt;column&gt;_length</c>:
/// <c>citext</c> takes no length of its own, unlike <c>varchar(n)</c>). A write that skips the domain (raw SQL, a
/// future import) cannot store a value the code would not read back.
/// </summary>
internal sealed class ValueChecksConvention : IModelFinalizingConvention
{
    /// <summary>
    /// The longest identifier PostgreSQL keeps whole (NAMEDATALEN - 1 bytes); a longer name would be cut, and two cut
    /// names could clash.
    /// </summary>
    private const int MaxIdentifierLength = 63;

    /// <inheritdoc />
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes().Where(static t => t.BaseType is null && !t.IsOwned()))
        {
            if (entityType.GetTableName() is not { } table)
            {
                continue;
            }

            var store = StoreObjectIdentifier.Table(table, entityType.GetSchema());
            foreach (var property in PropertiesOf(entityType))
            {
                if (property.GetColumnName(store) is not { } column)
                {
                    continue;
                }

                if (EnumCheck(property, column) is { } values)
                {
                    Add(entityType, $"ck_{table}_{column}", values);
                }

                if (property.GetColumnType() == "citext" && property.GetMaxLength() is { } length)
                {
                    Add(entityType, $"ck_{table}_{column}_length", string.Create(CultureInfo.InvariantCulture, $"char_length({Quote(column)}) <= {length}"));
                }
            }
        }
    }

    /// <summary>
    /// The condition an enum's column holds, or <see langword="null"/> for a property that is no enum (or a set of flags,
    /// whose combinations are values too).
    /// </summary>
    /// <param name="property">The property.</param>
    /// <param name="column">Its column.</param>
    /// <returns>The condition.</returns>
    private static string? EnumCheck(IConventionProperty property, string column)
    {
        var type = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (!type.IsEnum || type.IsDefined(typeof(FlagsAttribute), inherit: false))
        {
            return null;
        }

        var provider = property.GetProviderClrType() ?? property.GetValueConverter()?.ProviderClrType;
        var values = provider == typeof(string)
            ? Enum.GetNames(type).Select(static name => $"'{name.Replace("'", "''", StringComparison.Ordinal)}'")
            : Enum.GetValues(type).Cast<object>().Select(static value => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)).Distinct();
        return $"{Quote(column)} IN ({string.Join(", ", values)})";
    }

    /// <summary>
    /// The properties stored in an entity's table: its own and those of its complex properties, at any depth.
    /// </summary>
    /// <param name="type">The entity or complex type.</param>
    /// <returns>The properties.</returns>
    private static IEnumerable<IConventionProperty> PropertiesOf(IConventionTypeBase type)
        => type.GetDeclaredProperties().Concat(type.GetDeclaredComplexProperties().SelectMany(static c => PropertiesOf(c.ComplexType)));

    /// <summary>
    /// Adds a check constraint unless the model already holds one of the name.
    /// </summary>
    /// <param name="entityType">The entity.</param>
    /// <param name="name">The constraint's name.</param>
    /// <param name="sql">Its condition.</param>
    private static void Add(IConventionEntityType entityType, string name, string sql)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(name) > MaxIdentifierLength)
        {
            throw new InvalidOperationException($"The check constraint name {name} is longer than PostgreSQL keeps ({MaxIdentifierLength} bytes): give the column a shorter name.");
        }

        if (entityType.FindCheckConstraint(name) is null)
        {
            entityType.AddCheckConstraint(name, sql, fromDataAnnotation: false);
        }
    }

    /// <summary>
    /// Quotes a column's name, since some are reserved words (<c>order</c>, <c>check</c>).
    /// </summary>
    /// <param name="column">The name.</param>
    /// <returns>The quoted name.</returns>
    private static string Quote(string column) => $"\"{column.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
