using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Integrations.Scim.Connections.Persistence;

/// <summary>
/// Maps the provisioning connections (<c>scim_connections</c> of the master database).
/// </summary>
internal sealed class ScimConnectionConfiguration : IEntityTypeConfiguration<ScimConnection>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScimConnection> builder)
    {
        builder.ToTable("scim_connections", static table =>
            table.HasCheckConstraint("ck_scim_connections_token_hash", $"octet_length(token_hash) = {ScimConnection.HashLength}"));
        builder.Property(static c => c.Name).HasMaxLength(ScimConnection.NameMaxLength);
        builder.Property(static c => c.OrganizationUnitId).HasComment("organization_units.id of the organization's database, no foreign key");
        builder.Property(static c => c.RoleId).HasComment("roles.id, no foreign key: a role that is gone stops the connection from creating people");
        builder.HasIndex(static c => new { c.OrganizationId, c.CreatedAt });
        builder.HasIndex(static c => c.CreatedById);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static c => c.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(static c => c.CreatedById).OnDelete(DeleteBehavior.SetNull);
    }
}
