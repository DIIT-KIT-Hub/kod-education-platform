using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.SignerGroups.Domain;

namespace ODC.Modules.Documents.SignerGroups.Persistence;

/// <summary>
/// Maps the groups of signers.
/// </summary>
internal sealed class SignerGroupConfiguration : IEntityTypeConfiguration<SignerGroup>, IEntityTypeConfiguration<SignerGroupMember>
{
    /// <summary>
    /// The unique index of the names.
    /// </summary>
    public const string NameIndex = "ix_signer_groups_name";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignerGroup> builder)
    {
        builder.ToTable("signer_groups");
        builder.Property(static g => g.Name).HasMaxLength(SignerGroup.NameMaxLength).HasColumnType("citext");

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static g => g.Name).IsUnique().HasDatabaseName(NameIndex);

        builder.HasMany(static g => g.Members)
            .WithOne()
            .HasForeignKey(static m => m.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SignerGroupMember> builder)
    {
        builder.ToTable("signer_group_members");
        builder.HasIndex(static m => new { m.GroupId, m.UserId }).IsUnique();

        builder.HasOne(static m => m.User)
            .WithMany()
            .HasForeignKey(static m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
