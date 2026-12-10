using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Signing.Domain;

namespace ODC.Modules.Documents.Signing.Persistence;

/// <summary>
/// Maps the operator's approvals of trust lists (master database).
/// </summary>
internal sealed class TrustApprovalConfiguration : IEntityTypeConfiguration<TrustApproval>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TrustApproval> builder)
    {
        builder.ToTable("trust_list_approvals");
        builder.Property(static a => a.Value).HasMaxLength(TrustApproval.ValueMaxLength);
        builder.Property(static a => a.Description).HasMaxLength(TrustApproval.DescriptionMaxLength);
        builder.Property(static a => a.ListTag).HasMaxLength(TrustApproval.ListTagMaxLength);
        builder.HasIndex(static a => new { a.Kind, a.Value }).IsUnique();
    }
}
