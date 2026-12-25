using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Persistence;

/// <summary>
/// Maps the cards of the contracts, the changes of their terms and the marks of their reminders.
/// </summary>
internal sealed class ContractConfiguration : IEntityTypeConfiguration<ContractTerms>, IEntityTypeConfiguration<ContractTermChange>, IEntityTypeConfiguration<ContractNotice>
{
    /// <summary>
    /// The unique index: a document has one card.
    /// </summary>
    public const string DocumentIndex = "ix_contract_terms_document_id";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ContractTerms> builder)
    {
        builder.ToTable("contract_terms", static table =>
        {
            table.HasCheckConstraint("ck_contract_terms_days", "ends_on >= starts_on");
            table.HasCheckConstraint("ck_contract_terms_amount", "amount >= 0 AND (amount IS NULL) = (currency IS NULL)");
            table.HasCheckConstraint("ck_contract_terms_currency_code", "currency ~ '^[A-Z]{3}$'");
            table.HasCheckConstraint("ck_contract_terms_prolonged", "prolongation <> 'Automatic' OR (ends_on IS NOT NULL AND prolongation_months >= 1 AND notice_days >= 1 AND notice_on IS NOT NULL)");
            table.HasCheckConstraint("ck_contract_terms_closed", "(closure IS NULL) = (closed_on IS NULL) AND (closure IS NULL) = (closed_at IS NULL)");
        });
        builder.Property(static t => t.Number).HasMaxLength(ContractTerms.NumberMaxLength);
        builder.Property(static t => t.Subject).HasMaxLength(ContractTerms.SubjectMaxLength);
        builder.Property(static t => t.Amount).HasPrecision(18, 2);
        builder.Property(static t => t.Currency).HasMaxLength(ContractTerms.CurrencyLength);
        builder.Property(static t => t.Notes).HasMaxLength(ContractTerms.NotesMaxLength);
        builder.Property(static t => t.DisagreementNote).HasMaxLength(ContractTerms.DisagreementNoteMaxLength);
        builder.Property(static t => t.CloseReason).HasMaxLength(ContractTerms.ReasonMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static t => t.DocumentId).IsUnique().HasDatabaseName(DocumentIndex);

        // What the background work looks for, and the order of the register.
        builder.HasIndex(static t => t.EndsOn).HasFilter("closure IS NULL").HasDatabaseName("ix_contract_terms_ends_on_open");
        builder.HasIndex(static t => t.NoticeOn).HasFilter("closure IS NULL AND notice_on IS NOT NULL").HasDatabaseName("ix_contract_terms_notice_on_open");
        builder.HasIndex(static t => t.ResponsibleId);

        builder.HasOne(static t => t.Document)
            .WithOne()
            .HasForeignKey<ContractTerms>(static t => t.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static t => t.Responsible)
            .WithMany()
            .HasForeignKey(static t => t.ResponsibleId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static t => t.ClosedBy)
            .WithMany()
            .HasForeignKey(static t => t.ClosedById)
            .OnDelete(DeleteBehavior.Restrict);

        // A unit that is gone leaves the contract with the unit of its document.
        builder.HasOne(static t => t.Unit)
            .WithMany()
            .HasForeignKey(static t => t.UnitId)
            .OnDelete(DeleteBehavior.SetNull);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ContractTermChange> builder)
    {
        builder.ToTable("contract_term_changes");
        builder.Property(static c => c.Before).HasMaxLength(ContractTermChange.ValueMaxLength);
        builder.Property(static c => c.After).HasMaxLength(ContractTermChange.ValueMaxLength);
        builder.HasIndex(static c => new { c.DocumentId, c.ChangedAt });
        builder.HasIndex(static c => c.BasisId).HasFilter("basis_id IS NOT NULL");

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static c => c.BasisId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(static c => c.User)
            .WithMany()
            .HasForeignKey(static c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ContractNotice> builder)
    {
        builder.ToTable("contract_notices");

        // The claim of a reminder: the second server of a race is refused by it.
        builder.HasIndex(static n => new { n.ContractId, n.Kind, n.Day, n.Days }).IsUnique();

        builder.HasOne<ContractTerms>()
            .WithMany()
            .HasForeignKey(static n => n.ContractId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
