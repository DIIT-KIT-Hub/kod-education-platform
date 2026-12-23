using System.Collections.Frozen;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The tables of the master's model by what the application role may do with them
/// (<see cref="OrganizationDatabaseAdmin.MasterAccessOf"/>). The names come from the model, so the platform names no table
/// of a module: each module says which of its entities are only added (<see cref="Modules.ModuleData.AppendOnly"/>).
/// </summary>
/// <param name="All">Every table of the schema <c>public</c>.</param>
/// <param name="AppendOnly">Those the role only reads and adds to.</param>
public sealed record MasterTables(IReadOnlySet<string> All, IReadOnlySet<string> AppendOnly)
{
    /// <summary>
    /// Reads the tables from the master's model.
    /// </summary>
    /// <param name="model">The model of a <see cref="MasterDbContext"/>.</param>
    /// <returns>The tables.</returns>
    public static MasterTables Of(IModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new MasterTables(
            model.GetRelationalModel().Tables
                .Where(static t => t.Schema is null or "public")
                .Select(static t => t.Name)
                .ToFrozenSet(StringComparer.Ordinal),
            NamesOf(model, DataPlacement.AppendOnly).ToFrozenSet(StringComparer.Ordinal));
    }

    /// <summary>
    /// The tables of entities. One the model does not map to a table is refused: skipped, its protection would vanish unnoticed.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="entities">The entities.</param>
    /// <returns>The names of the tables.</returns>
    internal static IReadOnlyList<string> NamesOf(IModel model, IEnumerable<Type> entities)
    {
        List<string> names = [];
        foreach (var entity in entities)
        {
            names.Add(model.FindEntityType(entity)?.GetTableName()
                ?? throw new InvalidOperationException($"{entity.Name} has no table in this database: the list of a module's or the platform's entities (ModuleData, DataPlacement) names the wrong database."));
        }

        return names;
    }
}
