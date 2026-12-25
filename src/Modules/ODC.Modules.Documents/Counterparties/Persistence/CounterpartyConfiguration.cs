using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Counterparties.Persistence;

/// <summary>
/// Maps the directory of counterparties and the counterparties the documents name.
/// </summary>
internal sealed class CounterpartyConfiguration :
    IEntityTypeConfiguration<Counterparty>,
    IEntityTypeConfiguration<CounterpartyContact>,
    IEntityTypeConfiguration<DocumentCounterparty>,
    IEntityTypeConfiguration<SentVersionCounterparty>
{
    /// <summary>
    /// The unique index of the codes of the legal entities.
    /// </summary>
    public const string EdrpouIndex = "ix_counterparties_edrpou";

    /// <summary>
    /// The unique index of the taxpayer numbers of the entrepreneurs and the people.
    /// </summary>
    public const string TaxNumberIndex = "ix_counterparties_tax_number";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Counterparty> builder)
    {
        builder.ToTable("counterparties", static table =>
        {
            table.HasCheckConstraint("ck_counterparties_name", "btrim(name::text) <> ''");
            table.HasCheckConstraint("ck_counterparties_edrpou", $"edrpou ~ '^[0-9]{{{EdrpouCode.Length}}}$'");
            table.HasCheckConstraint("ck_counterparties_tax_number", $"tax_number ~ '^[0-9]{{{TaxNumber.Length}}}$'");

            // A legal entity has its public code and nothing else; an entrepreneur always has a taxpayer number.
            table.HasCheckConstraint(
                "ck_counterparties_code",
                "(kind = 'LegalEntity' AND edrpou IS NOT NULL AND tax_number IS NULL) OR (kind = 'Entrepreneur' AND edrpou IS NULL AND tax_number IS NOT NULL) OR (kind = 'Individual' AND edrpou IS NULL)");
        });
        builder.Property(static c => c.Name).HasMaxLength(Counterparty.NameMaxLength).HasColumnType("citext");
        builder.Property(static c => c.ShortName).HasMaxLength(Counterparty.ShortNameMaxLength);
        builder.Property(static c => c.Edrpou).HasMaxLength(EdrpouCode.Length);
        builder.Property(static c => c.TaxNumber).HasMaxLength(TaxNumber.Length);
        builder.Property(static c => c.Address).HasMaxLength(Counterparty.AddressMaxLength);
        builder.Property(static c => c.Note).HasMaxLength(Counterparty.NoteMaxLength);
        builder.Property(static c => c.SearchText).HasMaxLength(Counterparty.SearchTextMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static c => c.Edrpou).IsUnique().HasFilter("edrpou IS NOT NULL").HasDatabaseName(EdrpouIndex);
        builder.HasIndex(static c => c.TaxNumber).IsUnique().HasFilter("tax_number IS NOT NULL").HasDatabaseName(TaxNumberIndex);
        builder.HasIndex(static c => c.Name);

        // The search by a part of the names or of the public code reads this, not the table.
        builder.HasIndex(static c => c.SearchText, "ix_counterparties_search_text_trgm").HasDatabaseName("ix_counterparties_search_text_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");

        builder.HasMany(static c => c.Contacts)
            .WithOne()
            .HasForeignKey(static c => c.CounterpartyId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CounterpartyContact> builder)
    {
        builder.ToTable("counterparty_contacts", static table => table.HasCheckConstraint("ck_counterparty_contacts_order", "\"order\" >= 1"));
        builder.Property(static c => c.FullName).HasMaxLength(CounterpartyContact.FullNameMaxLength);
        builder.Property(static c => c.JobTitle).HasMaxLength(CounterpartyContact.PositionMaxLength);
        builder.Property(static c => c.Email).HasMaxLength(CounterpartyContact.EmailMaxLength);
        builder.Property(static c => c.Phone).HasMaxLength(CounterpartyContact.PhoneMaxLength);
        builder.Property(static c => c.Note).HasMaxLength(CounterpartyContact.NoteMaxLength);
        builder.HasIndex(static c => new { c.CounterpartyId, c.Order });
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentCounterparty> builder)
    {
        builder.ToTable("document_counterparties");
        builder.HasIndex(static c => new { c.DocumentId, c.CounterpartyId }).IsUnique();

        builder.HasOne(static c => c.Counterparty)
            .WithMany()
            .HasForeignKey(static c => c.CounterpartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentVersionCounterparty> builder)
    {
        builder.ToTable("document_sent_version_counterparties");
        builder.HasIndex(static c => new { c.SentVersionId, c.CounterpartyId }).IsUnique();

        builder.HasOne(static c => c.Counterparty)
            .WithMany()
            .HasForeignKey(static c => c.CounterpartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
