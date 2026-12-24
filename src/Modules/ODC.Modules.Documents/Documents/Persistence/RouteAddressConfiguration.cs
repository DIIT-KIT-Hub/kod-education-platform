using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Persistence;

/// <summary>
/// Maps the steps of routes addressed to positions and groups.
/// </summary>
internal sealed class RouteAddressConfiguration : IEntityTypeConfiguration<DocumentRouteAddress>
{
    /// <summary>
    /// The form of an address: a position names its role, a group does not, and a person has no address.
    /// </summary>
    public const string SourceCheck = "(kind = 'Position' AND role_id IS NOT NULL) OR (kind = 'Group' AND role_id IS NULL)";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentRouteAddress> builder)
    {
        builder.ToTable("document_route_addresses", static table =>
        {
            table.HasCheckConstraint("ck_document_route_addresses_source", SourceCheck);
            table.HasCheckConstraint("ck_document_route_addresses_stage", "stage >= 1");
            table.HasCheckConstraint("ck_document_route_addresses_days_limit", "days_limit BETWEEN 1 AND 365");
        });
        builder.Property(static a => a.Name).HasMaxLength(RouteAddress.NameMaxLength);
        builder.Property(static a => a.SourceId).HasComment("The unit of the position or the group; no foreign key: the step keeps its name when either is gone.");
        builder.Property(static a => a.RoleId).HasComment("A role of the master database (no foreign key across databases).");
        builder.HasIndex(static a => new { a.DocumentId, a.Order }).IsUnique();

        // The steps still waiting for their people: the background work, and whether a group may be deleted.
        builder.HasIndex(static a => a.SourceId).HasFilter("resolved_at IS NULL").HasDatabaseName("ix_document_route_addresses_source_id_unresolved");
    }
}
