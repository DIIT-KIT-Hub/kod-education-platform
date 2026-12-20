using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Auditing;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.ArchitectureTests.Localization;

/// <summary>
/// The audit log shows what an action changed by the names of the classes and properties the record keeps; the client
/// translates them (<c>shared/i18n/auditNames.ts</c>). Every entity and property an audit record may hold has a name there,
/// so a new one never reaches the reader as an identifier of the code.
/// </summary>
public sealed partial class AuditNamesTests
{
    [Fact]
    public void Every_recorded_entity_and_property_has_a_name_in_the_client()
    {
        var source = File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Client", "src", "shared", "i18n", "auditNames.ts"));
        var entities = Keys(source, "auditEntityNames");
        var fields = Keys(source, "auditFieldNames");

        using var master = new MasterDbContext(Options<MasterDbContext>());
        using var organization = new OrganizationDbContext(Options<OrganizationDbContext>());
        var shapes = master.Model.GetEntityTypes().Concat(organization.Model.GetEntityTypes()).Select(AuditChanges.ShapeOf).Where(static s => !s.Ignored).ToList();
        var recorded = shapes.Select(static s => s.Name).ToHashSet(StringComparer.Ordinal);

        // A property is named once for every entity, the path of a complex one by its parts ("Certificate.SerialNumber").
        var properties = shapes.SelectMany(static s => s.Fields).SelectMany(static f => f.Name.Split('.')).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(recorded.Except(entities, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Empty(properties.Except(fields, StringComparer.Ordinal).Order(StringComparer.Ordinal));

        // No name is left of what the record no longer holds.
        Assert.Empty(entities.Except(recorded, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Empty(fields.Except(properties, StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// The keys of an object of names in the client's source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="name">The constant.</param>
    /// <returns>The keys.</returns>
    private static HashSet<string> Keys(string source, string name)
    {
        var start = source.IndexOf($"export const {name}", StringComparison.Ordinal);
        Assert.True(start >= 0, $"auditNames.ts exports no {name}.");
        var end = source.IndexOf("\n};", start, StringComparison.Ordinal);
        return Key().Matches(source[start..end]).Select(static m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// A key at the beginning of a line of the object.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"^    ""?([\w.]+)""?: ", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Key();

    /// <summary>
    /// The options of a context on PostgreSQL, never connected.
    /// </summary>
    /// <typeparam name="TContext">The context.</typeparam>
    /// <returns>The options.</returns>
    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql("Host=localhost;Database=odc_never_opened").UseSnakeCaseNamingConvention().Options;
}
