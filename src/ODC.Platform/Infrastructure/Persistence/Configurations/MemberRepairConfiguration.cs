using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="MemberRepair"/> (<c>member_repairs</c> of the master, written with raw SQL by
/// <see cref="MemberRepairs"/>: keep the column names).
/// </summary>
internal sealed class MemberRepairConfiguration : IEntityTypeConfiguration<MemberRepair>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MemberRepair> builder)
    {
        builder.ToTable("member_repairs");
        ModelRules.AsQueue(builder);
        builder.HasKey(static r => r.Id);
        builder.Property(static r => r.Id).ValueGeneratedNever();
        builder.Property(static r => r.OrganizationId).HasComment("Null: every organization of the account");
        builder.HasOne<User>().WithMany().HasForeignKey(static r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static r => r.OrganizationId).OnDelete(DeleteBehavior.Cascade);

        // One row per account and place, "every organization" (null) being a place too: repeated requests are one row.
        builder.HasIndex(static r => new { r.UserId, r.OrganizationId }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(static r => r.NextAttemptAt);
    }
}
