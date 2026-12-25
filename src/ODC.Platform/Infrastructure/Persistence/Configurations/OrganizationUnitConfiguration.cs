using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Organization;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="OrganizationUnit"/> (an organization's database). The unit type is referred to by identifier only: the
/// catalog lives in the master database.
/// </summary>
internal sealed class OrganizationUnitConfiguration : IEntityTypeConfiguration<OrganizationUnit>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OrganizationUnit> builder)
    {
        builder.ToTable("organization_units", static table => table.HasCheckConstraint("ck_organization_units_edrpou", "edrpou ~ '^[0-9]{8}$'"));

        // PostgreSQL "xmin": two administrators changing one unit at once cannot both win (409 concurrency).
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(static u => u.Code).HasMaxLength(OrganizationUnit.CodeMaxLength).HasColumnType("citext");
        builder.Property(static u => u.Name).HasMaxLength(OrganizationUnit.NameMaxLength).HasColumnType("citext");
        builder.Property(static u => u.ShortName).HasMaxLength(OrganizationUnit.ShortNameMaxLength);
        builder.Property(static u => u.Edrpou).HasMaxLength(EdrpouCode.Length);
        builder.HasIndex(static u => u.Code).IsUnique();
        builder.HasIndex(static u => u.ParentId);
        builder.HasIndex(static u => u.TypeId);
        builder.Property(static u => u.TypeId).HasComment("A unit type of the catalog (unit_types of the master database); no foreign key across databases.");
        builder.HasOne(static u => u.Parent)
            .WithMany(static u => u.Children)
            .HasForeignKey(static u => u.ParentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
