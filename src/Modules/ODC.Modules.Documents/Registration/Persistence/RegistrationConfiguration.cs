using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Registration.Persistence;

/// <summary>
/// Maps the registration journals, their counters and their lines.
/// </summary>
internal sealed class RegistrationConfiguration :
    IEntityTypeConfiguration<RegistrationJournal>,
    IEntityTypeConfiguration<RegistrationJournalUnit>,
    IEntityTypeConfiguration<RegistrationJournalCounter>,
    IEntityTypeConfiguration<DocumentRegistration>
{
    /// <summary>
    /// The unique index of the codes: one for the journals of documents, one for those of the appeals.
    /// </summary>
    public const string CodeIndex = "ix_registration_journals_code";

    /// <summary>
    /// The unique index of the names, apart in the same way.
    /// </summary>
    public const string NameIndex = "ix_registration_journals_name";

    /// <summary>
    /// The unique index of the numbers of a journal's year.
    /// </summary>
    public const string NumberIndex = "ix_document_registrations_number";

    /// <summary>
    /// The unique index of what a correspondent of the directory sent.
    /// </summary>
    public const string DirectoryDuplicateIndex = "ix_document_registrations_correspondent_document";

    /// <summary>
    /// The unique index of what a correspondent outside the directory sent.
    /// </summary>
    public const string NamedDuplicateIndex = "ix_document_registrations_named_document";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RegistrationJournal> builder)
    {
        // The migration writes the built-in rows once; what the organization sets on them lives in the same rows.
        builder.ToTable("registration_journals", static table =>
        {
            table.HasCheckConstraint("ck_registration_journals_code", "code ~ '^[A-Za-z0-9_-]+$'");
            table.HasCheckConstraint("ck_registration_journals_name", "btrim(name::text) <> ''");
            table.HasCheckConstraint("ck_registration_journals_index_template", "position('{n}' in index_template) > 0");
        });
        builder.Property(static j => j.Code).HasMaxLength(RegistrationJournal.CodeMaxLength).HasColumnType("citext");
        builder.Property(static j => j.Name).HasMaxLength(RegistrationJournal.NameMaxLength).HasColumnType("citext");
        builder.Property(static j => j.IndexTemplate).HasMaxLength(NumberTemplates.MaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        // The journals of the citizens' appeals are apart from the others here too: an organization that already has a journal
        // of its own with the same code or name keeps it.
        builder.HasIndex(static j => new { j.Code, j.IsForAppeals }).IsUnique().HasDatabaseName(CodeIndex);
        builder.HasIndex(static j => new { j.Name, j.IsForAppeals }).IsUnique().HasDatabaseName(NameIndex);

        builder.HasMany(static j => j.Units)
            .WithOne()
            .HasForeignKey(static u => u.JournalId)
            .OnDelete(DeleteBehavior.Cascade);

        // The journals of the citizens' appeals are on no list and in no choice of documents.
        builder.HasQueryFilter(static j => !j.IsForAppeals);
        builder.Property(static j => j.IsForAppeals).HasDefaultValue(false);

        builder.HasData(BuiltInRegistrationJournals.All.Concat(BuiltInAppealJournals.All).Select(static j => new
        {
            j.Id,
            j.Code,
            j.Name,
            j.Flow,
            j.IndexTemplate,
            j.SortOrder,
            j.IsActive,
            j.IsBuiltIn,
            j.IsForAppeals,
        }));
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RegistrationJournalUnit> builder)
    {
        builder.ToTable("registration_journal_units");
        builder.HasKey(static u => new { u.JournalId, u.UnitId });

        builder.HasOne<OrganizationUnit>()
            .WithMany()
            .HasForeignKey(static u => u.UnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RegistrationJournalCounter> builder)
    {
        builder.ToTable("registration_journal_counters", static table => table.HasCheckConstraint("ck_registration_journal_counters_last_number", "last_number >= 0"));
        builder.HasKey(static c => new { c.JournalId, c.Year });
        builder.Property(static c => c.Year).ValueGeneratedNever();

        builder.HasOne<RegistrationJournal>()
            .WithMany()
            .HasForeignKey(static c => c.JournalId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentRegistration> builder)
    {
        builder.ToTable("document_registrations", static table =>
        {
            table.HasCheckConstraint("ck_document_registrations_number", "number >= 1");
            table.HasCheckConstraint("ck_document_registrations_counts", "sheet_count >= 0 AND annex_count >= 0");
            table.HasCheckConstraint("ck_document_registrations_correspondent", "flow <> 'Incoming' OR (correspondent_name IS NOT NULL AND correspondent_key IS NOT NULL)");
        });
        builder.HasKey(static r => r.DocumentId);
        builder.Property(static r => r.DocumentId).ValueGeneratedNever();
        builder.Property(static r => r.Index).HasColumnName("registration_index").HasMaxLength(Document.RegistrationNumberMaxLength);
        builder.Property(static r => r.CorrespondentName).HasMaxLength(DocumentRegistration.CorrespondentNameMaxLength);
        builder.Property(static r => r.CorrespondentKey).HasMaxLength(DocumentRegistration.CorrespondentNameMaxLength);
        builder.Property(static r => r.CorrespondentNumber).HasMaxLength(DocumentRegistration.CorrespondentNumberMaxLength).HasColumnType("citext");
        builder.Property(static r => r.Summary).HasMaxLength(DocumentRegistration.SummaryMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        // The book is read in this order.
        builder.HasIndex(static r => new { r.JournalId, r.Year, r.Number }).IsUnique().HasDatabaseName(NumberIndex);
        builder.HasIndex(static r => new { r.JournalId, r.RegisteredOn });

        // The same document of a correspondent is registered once, whichever journal took it.
        builder.HasIndex(static r => new { r.CorrespondentId, r.CorrespondentNumber, r.CorrespondentDate }, DirectoryDuplicateIndex)
            .IsUnique()
            .HasFilter("flow = 'Incoming' AND correspondent_id IS NOT NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL")
            .HasDatabaseName(DirectoryDuplicateIndex);
        builder.HasIndex(static r => new { r.CorrespondentKey, r.CorrespondentNumber, r.CorrespondentDate }, NamedDuplicateIndex)
            .IsUnique()
            .HasFilter("flow = 'Incoming' AND correspondent_id IS NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL")
            .HasDatabaseName(NamedDuplicateIndex);

        builder.HasOne<Document>()
            .WithOne()
            .HasForeignKey<DocumentRegistration>(static r => r.DocumentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<RegistrationJournal>()
            .WithMany()
            .HasForeignKey(static r => r.JournalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Counterparty>()
            .WithMany()
            .HasForeignKey(static r => r.CorrespondentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static r => r.RegisteredById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
