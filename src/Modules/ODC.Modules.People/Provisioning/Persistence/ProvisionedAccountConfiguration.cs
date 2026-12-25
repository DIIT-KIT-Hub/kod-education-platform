using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.People.Provisioning.Persistence;

/// <summary>
/// Maps the marks of the accounts created by a connection (<c>provisioned_accounts</c> of the master database).
/// </summary>
internal sealed class ProvisionedAccountConfiguration : IEntityTypeConfiguration<ProvisionedAccount>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ProvisionedAccount> builder)
    {
        builder.ToTable("provisioned_accounts");
        builder.Property(static a => a.ConnectionId).HasComment("scim_connections.id, no foreign key: another module's table");
        builder.Property(static a => a.ConnectionName).HasMaxLength(ProvisionedAccount.ConnectionNameMaxLength);
        builder.Property(static a => a.OrganizationUnitId).HasComment("organization_units.id of the organization's database, no foreign key");
        builder.Property(static a => a.RoleId).HasComment("roles.id, no foreign key: the mark outlives the role");
        builder.Property(static a => a.ExternalId).HasMaxLength(ProvisionedAccount.ExternalIdMaxLength);

        // One mark per account; a person of the organization's system is one account of the connection.
        builder.HasIndex(static a => a.UserId).IsUnique();
        builder.HasIndex(static a => new { a.ConnectionId, a.ExternalId }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(static a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static a => a.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }
}
