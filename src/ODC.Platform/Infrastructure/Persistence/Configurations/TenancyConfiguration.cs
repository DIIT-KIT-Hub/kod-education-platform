using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the registry of organizations (<c>organizations</c>), the memberships of accounts (<c>memberships</c>) and their
/// participation in other organizations (<c>participations</c>) in the master database.
/// </summary>
internal sealed class TenancyConfiguration : IEntityTypeConfiguration<Organization>, IEntityTypeConfiguration<Membership>, IEntityTypeConfiguration<Participation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("organizations");
        builder.Property(static o => o.Id).ValueGeneratedNever();
        builder.Property(static o => o.Code).HasMaxLength(OrganizationUnit.CodeMaxLength).HasColumnType("citext");
        builder.Property(static o => o.Name).HasMaxLength(OrganizationUnit.NameMaxLength);
        builder.Property(static o => o.ShortName).HasMaxLength(OrganizationUnit.ShortNameMaxLength);
        builder.Property(static o => o.DatabaseName).HasMaxLength(Organization.DatabaseNameMaxLength);
        builder.Property(static o => o.State).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(static o => o.IsActive);
        builder.Property(static o => o.SchemaVersion).HasMaxLength(Organization.SchemaVersionMaxLength);
        builder.Property(static o => o.OwnerPassword).HasMaxLength(1024);
        builder.Property(static o => o.AppPassword).HasMaxLength(1024);
        builder.Property(static o => o.PendingOwnerPassword).HasMaxLength(1024);
        builder.Property(static o => o.PendingAppPassword).HasMaxLength(1024);
        builder.Property(static o => o.CreationStep).HasConversion<string>().HasMaxLength(16);
        builder.Property(static o => o.DeletionError).HasMaxLength(Organization.DeletionErrorMaxLength);
        builder.Property(static o => o.DeletionTicket).HasMaxLength(Organization.DeletionTicketMaxLength);

        // PostgreSQL "xmin": two administrators (or servers) changing the state of one organization at once cannot both
        // win (a suspension racing a deletion, two rotations).
        builder.Property<uint>("Version").IsRowVersion();
        builder.Property(static o => o.FileKey).HasMaxLength(1024);
        builder.Property(static o => o.PreviousFileKey).HasMaxLength(1024);
        builder.HasIndex(static o => o.Code).IsUnique();
        builder.HasIndex(static o => o.DatabaseName).IsUnique();
        builder.HasOne<UnitType>().WithMany().HasForeignKey(static o => o.RootTypeId).OnDelete(DeleteBehavior.SetNull);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("memberships");
        builder.HasKey(static m => new { m.UserId, m.OrganizationId });
        builder.HasIndex(static m => m.OrganizationId);
        builder.HasOne<User>().WithMany().HasForeignKey(static m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static m => m.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Participation> builder)
    {
        builder.ToTable("participations");
        builder.HasKey(static p => new { p.UserId, p.OrganizationId });
        builder.HasIndex(static p => p.OrganizationId);
        builder.HasOne<User>().WithMany().HasForeignKey(static p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static p => p.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }
}
