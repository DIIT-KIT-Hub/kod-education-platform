using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Signing.Persistence;

/// <summary>
/// Maps the evidence of the confirmed taxpayer numbers (master database).
/// </summary>
internal sealed class TaxNumberConfirmationConfiguration : IEntityTypeConfiguration<TaxNumberConfirmation>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TaxNumberConfirmation> builder)
    {
        builder.ToTable("tax_number_confirmations");
        builder.Property(static c => c.CertificateIssuer).HasMaxLength(TaxNumberConfirmation.IssuerMaxLength);
        builder.Property(static c => c.CertificateSerialNumber).HasMaxLength(TaxNumberConfirmation.SerialNumberMaxLength);
        builder.HasIndex(static c => c.UserId);
        builder.Property(static c => c.StatementHash).IsRequired();
        builder.HasOne<User>().WithMany().HasForeignKey(static c => c.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(static c => c.StatementHash, TaxNumberConfirmation.StatementHashIndex).IsUnique().HasDatabaseName(TaxNumberConfirmation.StatementHashIndex);
    }
}
