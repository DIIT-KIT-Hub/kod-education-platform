using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Persistence;

/// <summary>
/// Maps the document aggregate.
/// </summary>
internal sealed class DocumentConfiguration :
    IEntityTypeConfiguration<Document>,
    IEntityTypeConfiguration<DocumentSigner>,
    IEntityTypeConfiguration<DocumentSignature>,
    IEntityTypeConfiguration<AnnulledSignature>,
    IEntityTypeConfiguration<DocumentRefusal>,
    IEntityTypeConfiguration<SentVersion>,
    IEntityTypeConfiguration<SentVersionSigner>,
    IEntityTypeConfiguration<DocumentTag>,
    IEntityTypeConfiguration<SentVersionTag>
{
    /// <summary>
    /// The name of the sequence that issues document registration numbers.
    /// </summary>
    public const string NumberSequence = "document_number_seq";

    /// <summary>
    /// The unique index of the registration numbers.
    /// </summary>
    public const string NumberIndex = "ix_documents_registration_number";

    /// <summary>
    /// The unique index of the acts of annulment: an act annuls one document.
    /// </summary>
    public const string AnnulmentIndex = "ix_documents_annulment_act_id";

    /// <summary>
    /// A seal names its organization as its certificate does; a person's signature names none.
    /// </summary>
    private const string SealCheck = "(kind = 'Seal' AND organization_code ~ '^[0-9]{8}$' AND organization_name IS NOT NULL) OR (kind = 'Signature' AND organization_code IS NULL AND organization_name IS NULL)";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.ToTable("documents", static table =>
        {
            table.HasCheckConstraint("ck_documents_fields", "jsonb_typeof(fields) = 'array'");
            table.HasCheckConstraint("ck_documents_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'");

            // A package has one level: an annex holds no annexes, and only an annex has a place in a package.
            table.HasCheckConstraint(
                "ck_documents_package",
                $"(package_id IS NULL) = (package_order IS NULL) AND package_id <> id AND package_order >= 1 AND annex_count BETWEEN 0 AND {Document.MaxAnnexes} AND (package_id IS NULL OR annex_count = 0)");

            // A journal gives a number with the day of the registration.
            table.HasCheckConstraint("ck_documents_registered_on", "registered_on IS NULL OR registration_number IS NOT NULL");

            // The file is uploaded, made from a template or made of a text; only a made one is awaited.
            table.HasCheckConstraint(
                "ck_documents_source",
                "(template_id IS NULL OR body_html IS NULL) AND (NOT awaits_file OR template_id IS NOT NULL OR body_html IS NOT NULL)");

            // A document signed elsewhere never goes along a route.
            table.HasCheckConstraint("ck_documents_imported", "origin <> 'Imported' OR (status IN ('Signed', 'Archived') AND submitted_at IS NULL)");

            // A document lies in a case since a moment, put there by somebody.
            table.HasCheckConstraint("ck_documents_case_file", "(case_file_id IS NULL) = (filed_at IS NULL) AND (case_file_id IS NULL) = (filed_by_id IS NULL)");

            // An annulled document, in the archive too, says since when; whatever is annulled was completed.
            table.HasCheckConstraint(
                "ck_documents_annulled",
                "(status = 'Annulled' OR (status = 'Archived' AND archived_from IS NOT DISTINCT FROM 'Annulled')) = (annulled_at IS NOT NULL)");

            // An act names the document it annuls, until that one is destroyed, and the reason; it is no annex, has none and is
            // annulled by nothing.
            table.HasCheckConstraint(
                "ck_documents_annulment_act",
                "(annuls_document_id IS NULL OR annulment_grounds IS NOT NULL) AND (annulment_grounds IS NULL OR (annulment_act_id IS NULL AND annulled_at IS NULL AND package_id IS NULL AND annex_count = 0))");
        });
        builder.Metadata.Model.AddSequence(NumberSequence);
        builder.Property(static d => d.RegistrationNumber).HasMaxLength(Document.RegistrationNumberMaxLength);
        builder.Property(static d => d.Title).HasMaxLength(Document.TitleMaxLength);
        builder.Property(static d => d.Description).HasMaxLength(Document.DescriptionMaxLength);
        builder.Property(static d => d.Fields).HasJsonList();
        builder.Property(static d => d.ConditionalStages).HasJsonList();
        builder.Property(static d => d.BodyHtml).HasMaxLength(Document.BodyHtmlMaxLength);
        builder.Property(static d => d.AwaitsFile).HasDefaultValue(false);
        builder.Property(static d => d.Origin).HasDefaultValue(DocumentOrigin.Created);
        builder.Property(static d => d.Flow).HasDefaultValue(DocumentFlow.Internal);
        builder.Property(static d => d.ComposedFrom).HasMaxLength(Document.ComposedFromLength).IsFixedLength();
        builder.HasOne<DocumentTemplate>()
            .WithMany()
            .HasForeignKey(static d => d.TemplateId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(static d => d.SignatureLevel).HasMaxLength(SignatureChain.LevelMaxLength).HasDefaultValue(SignatureChain.DefaultLevelOf(SignatureFormat.CAdES));
        builder.Property(static d => d.SignatureInternational).HasDefaultValue(false);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(static d => d.FirstSignature);
        builder.Ignore(static d => d.LatestSignature);

        ConfigureFile(builder.ComplexProperty(static d => d.File));

        builder.HasIndex(static d => d.RegistrationNumber).IsUnique().HasDatabaseName(NumberIndex);

        // The search of the list (the title or the number contains the term) reads these, not the table.
        builder.HasIndex(static d => d.Title, "ix_documents_title_trgm").HasDatabaseName("ix_documents_title_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static d => d.RegistrationNumber, "ix_documents_registration_number_trgm").HasDatabaseName("ix_documents_registration_number_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static d => new { d.Status, d.CreatedAt });

        // The filters of the register, each with the newest first: the days of registration, the author, the unit (these two
        // serve the foreign keys too). The participant is found by document_signers (user_id, status) and
        // document_sent_version_signers (user_id).
        builder.HasIndex(static d => d.CreatedAt);
        builder.HasIndex(static d => new { d.AuthorId, d.CreatedAt });
        builder.HasIndex(static d => new { d.OrganizationUnitId, d.CreatedAt });
        builder.HasIndex(static d => new { d.DocumentTypeId, d.CreatedAt });

        builder.HasOne(static d => d.DocumentType)
            .WithMany()
            .HasForeignKey(static d => d.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static d => d.Tags)
            .WithOne()
            .HasForeignKey(static t => t.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static d => d.Counterparties)
            .WithOne()
            .HasForeignKey(static c => c.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        // The main document of an annex; its annexes in their order.
        builder.Property(static d => d.AnnexCount).HasDefaultValue(0);
        builder.Property(static d => d.WaitsForPackage).HasDefaultValue(false);
        builder.HasIndex(static d => new { d.PackageId, d.PackageOrder });
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static d => d.PackageId)
            .OnDelete(DeleteBehavior.Restrict);

        // The case the document is filed into, in the order of the inventory. A case with documents is never deleted.
        builder.HasIndex(static d => new { d.CaseFileId, d.FiledAt });
        builder.HasOne<CaseFile>()
            .WithMany()
            .HasForeignKey(static d => d.CaseFileId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static d => d.FiledById)
            .OnDelete(DeleteBehavior.Restrict);

        // The act that annuls the document, and the document an act is about. A destroyed act leaves the document annulled; an
        // act whose document was destroyed stays one (its reason tells so) and goes to the archive by itself from then on.
        builder.Property(static d => d.AnnulmentGrounds).HasMaxLength(Document.AnnulmentGroundsMaxLength);
        builder.HasIndex(static d => d.AnnulmentActId).IsUnique().HasDatabaseName(AnnulmentIndex);
        builder.HasIndex(static d => d.AnnulsDocumentId);
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static d => d.AnnulmentActId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static d => d.AnnulsDocumentId)
            .OnDelete(DeleteBehavior.SetNull);

        // The documents finished within a period (the overview).
        builder.HasIndex(static d => d.CompletedAt);

        builder.HasOne(static d => d.Author)
            .WithMany()
            .HasForeignKey(static d => d.AuthorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static d => d.OrganizationUnit)
            .WithMany()
            .HasForeignKey(static d => d.OrganizationUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static d => d.Signers)
            .WithOne()
            .HasForeignKey(static s => s.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static d => d.Addresses)
            .WithOne()
            .HasForeignKey(static a => a.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        // Read with every document: a route moved on without them would go past a step nobody was found for yet.
        builder.Navigation(static d => d.Addresses).AutoInclude();

        // The people without an account hold the route the same way.
        builder.HasMany(static d => d.InvitedSigners)
            .WithOne()
            .HasForeignKey(static i => i.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(static d => d.InvitedSigners).AutoInclude();

        builder.HasMany(static d => d.Signatures)
            .WithOne()
            .HasForeignKey(static s => s.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static d => d.AnnulledSignatures)
            .WithOne()
            .HasForeignKey(static s => s.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static d => d.Refusals)
            .WithOne()
            .HasForeignKey(static r => r.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static d => d.SentVersion)
            .WithOne()
            .HasForeignKey<SentVersion>(static v => v.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentVersion> builder)
    {
        builder.ToTable("document_sent_versions", static table =>
        {
            table.HasCheckConstraint("ck_document_sent_versions_fields", "jsonb_typeof(fields) = 'array'");
            table.HasCheckConstraint("ck_document_sent_versions_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'");
        });
        builder.Property(static v => v.Title).HasMaxLength(Document.TitleMaxLength);
        builder.Property(static v => v.Description).HasMaxLength(Document.DescriptionMaxLength);
        builder.Property(static v => v.Fields).HasJsonList();
        builder.Property(static v => v.ConditionalStages).HasJsonList();
        builder.Property(static v => v.SignatureLevel).HasMaxLength(SignatureChain.LevelMaxLength);
        builder.Property(static v => v.SignatureInternational).HasDefaultValue(false);
        ConfigureFile(builder.ComplexProperty(static v => v.File));

        builder.HasOne(static v => v.OrganizationUnit)
            .WithMany()
            .HasForeignKey(static v => v.OrganizationUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static v => v.DocumentType)
            .WithMany()
            .HasForeignKey(static v => v.DocumentTypeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static v => v.Tags)
            .WithOne()
            .HasForeignKey(static t => t.SentVersionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static v => v.Counterparties)
            .WithOne()
            .HasForeignKey(static c => c.SentVersionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static v => v.Signers)
            .WithOne()
            .HasForeignKey(static s => s.SentVersionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static v => v.InvitedSigners)
            .WithOne()
            .HasForeignKey(static s => s.SentVersionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(static v => v.InvitedSigners).AutoInclude();
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentVersionSigner> builder)
    {
        builder.ToTable("document_sent_version_signers", static table =>
        {
            table.HasCheckConstraint("ck_document_sent_version_signers_stage", "stage >= 1");
            table.HasCheckConstraint("ck_document_sent_version_signers_days_limit", "days_limit BETWEEN 1 AND 365");
        });
        builder.Property(static s => s.Comment).HasMaxLength(DocumentSigner.CommentMaxLength);
        builder.Property(static s => s.AddressName).HasMaxLength(RouteAddress.NameMaxLength);
        builder.HasIndex(static s => new { s.SentVersionId, s.Order }).IsUnique();

        builder.HasOne(static s => s.ActedBy)
            .WithMany()
            .HasForeignKey(static s => s.ActedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static s => s.User)
            .WithMany()
            .HasForeignKey(static s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentTag> builder)
    {
        builder.ToTable("document_tags", static table => table.HasCheckConstraint("ck_document_tags_tag", "btrim(tag::text) <> ''"));
        builder.Property(static t => t.Tag).HasMaxLength(DocumentTag.MaxLength).HasColumnType("citext");
        builder.HasIndex(static t => new { t.DocumentId, t.Tag }).IsUnique();

        // The register's filter and the suggestions begin with the tag.
        builder.HasIndex(static t => t.Tag);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SentVersionTag> builder)
    {
        builder.ToTable("document_sent_version_tags");
        builder.Property(static t => t.Tag).HasMaxLength(DocumentTag.MaxLength).HasColumnType("citext");
        builder.HasIndex(static t => new { t.SentVersionId, t.Tag }).IsUnique();
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentRefusal> builder)
    {
        builder.ToTable("document_refusals", static table => table.HasCheckConstraint("ck_document_refusals_signer", InvitedSignerConfiguration.SignerCheck));
        builder.Property(static r => r.Reason).HasMaxLength(DocumentSigner.CommentMaxLength);
        builder.Property(static r => r.InvitedName).HasMaxLength(Invitee.NameMaxLength);
        builder.HasIndex(static r => r.DocumentId);

        builder.HasOne(static r => r.ActedForUser)
            .WithMany()
            .HasForeignKey(static r => r.ActedForUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static r => r.User)
            .WithMany()
            .HasForeignKey(static r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AnnulledSignature> builder)
    {
        builder.ToTable("annulled_signatures", static table =>
        {
            table.HasCheckConstraint("ck_annulled_signatures_signer", InvitedSignerConfiguration.SignerCheck);
            table.HasCheckConstraint("ck_annulled_signatures_seal", SealCheck);
        });
        builder.Property(static s => s.Kind).HasDefaultValue(SignatureKind.Signature);
        builder.Property(static s => s.OrganizationCode).HasMaxLength(EdrpouCode.Length);
        builder.Property(static s => s.OrganizationName).HasMaxLength(SealOwner.NameMaxLength);

        // The journal of the uses of the seal reads the annulled ones too.
        builder.HasIndex(static s => s.SignedAt).HasFilter("kind = 'Seal'").HasDatabaseName("ix_annulled_signatures_seal_uses");
        builder.Property(static s => s.Level).HasMaxLength(DocumentSignature.LevelMaxLength);
        builder.Property(static s => s.InvitedName).HasMaxLength(Invitee.NameMaxLength);
        builder.HasIndex(static s => s.DocumentId);

        ConfigureFile(builder.ComplexProperty(static s => s.File));
        builder.ComplexProperty(static s => s.SignedFile, static file =>
        {
            file.Property(static f => f.FileName).HasColumnName("signed_file_name").HasMaxLength(StoredFile.FileNameMaxLength);
            file.Property(static f => f.ContentType).HasColumnName("signed_file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
            file.Property(static f => f.Size).HasColumnName("signed_file_size");
            file.Property(static f => f.Sha256).HasColumnName("signed_file_sha256").HasMaxLength(64).IsFixedLength();
            file.Property(static f => f.StorageKey).HasColumnName("signed_file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
            file.Ignore(static f => f.IsPdf);
        });
        builder.ComplexProperty(static s => s.Certificate, static c =>
        {
            c.Property(static x => x.SubjectFullName).HasColumnName("cert_subject").HasMaxLength(256);
            c.Property(static x => x.SubjectOrganization).HasColumnName("cert_organization").HasMaxLength(256);
            c.Property(static x => x.SubjectTaxId).HasColumnName("cert_tax_id").HasMaxLength(32);
            c.Property(static x => x.IssuerName).HasColumnName("cert_issuer").HasMaxLength(256);
            c.Property(static x => x.SerialNumber).HasColumnName("cert_serial").HasMaxLength(128);
            c.Property(static x => x.ValidFrom).HasColumnName("cert_valid_from");
            c.Property(static x => x.ValidTo).HasColumnName("cert_valid_to");
        });

        builder.HasOne(static s => s.User)
            .WithMany()
            .HasForeignKey(static s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static s => s.ActedForUser)
            .WithMany()
            .HasForeignKey(static s => s.ActedForUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentSigner> builder)
    {
        builder.ToTable("document_signers", static table =>
        {
            table.HasCheckConstraint("ck_document_signers_stage", "stage >= 1");
            table.HasCheckConstraint("ck_document_signers_days_limit", "days_limit BETWEEN 1 AND 365");
        });
        builder.Property(static s => s.Comment).HasMaxLength(DocumentSigner.CommentMaxLength);
        builder.HasIndex(static s => new { s.DocumentId, s.Order }).IsUnique();
        builder.HasIndex(static s => new { s.UserId, s.Status });

        // Whoever is waited for by a deadline: the reminders, the overdue documents of the register and of the overview.
        builder.HasIndex(static s => s.DueAt).HasFilter("status = 'Pending' AND due_at IS NOT NULL").HasDatabaseName("ix_document_signers_due_at_pending");

        builder.HasOne(static s => s.User)
            .WithMany()
            .HasForeignKey(static s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // The step of an address (address_id) is no foreign key: both are rows of one document and go together.
        builder.HasOne(static s => s.ActedBy)
            .WithMany()
            .HasForeignKey(static s => s.ActedById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DocumentSignature> builder)
    {
        builder.ToTable("document_signatures", static table =>
        {
            table.HasCheckConstraint("ck_document_signatures_signer", InvitedSignerConfiguration.SignerCheck);
            table.HasCheckConstraint("ck_document_signatures_seal", SealCheck);
        });
        builder.Property(static s => s.Kind).HasDefaultValue(SignatureKind.Signature);
        builder.Property(static s => s.OrganizationCode).HasMaxLength(EdrpouCode.Length);
        builder.Property(static s => s.OrganizationName).HasMaxLength(SealOwner.NameMaxLength);

        // The journal of the uses of the seal: the newest first.
        builder.HasIndex(static s => s.SignedAt).HasFilter("kind = 'Seal'").HasDatabaseName("ix_document_signatures_seal_uses");
        builder.Property(static s => s.Level).HasMaxLength(DocumentSignature.LevelMaxLength);
        builder.Property(static s => s.InvitedName).HasMaxLength(Invitee.NameMaxLength);
        builder.Property(static s => s.SignedFileSha256).HasMaxLength(64).IsFixedLength();
        builder.HasIndex(static s => s.DocumentId);
        builder.HasIndex(static s => s.UserId);

        ConfigureFile(builder.ComplexProperty(static s => s.File));
        builder.ComplexProperty(static s => s.Certificate, static c =>
        {
            c.Property(static x => x.SubjectFullName).HasColumnName("cert_subject").HasMaxLength(256);
            c.Property(static x => x.SubjectOrganization).HasColumnName("cert_organization").HasMaxLength(256);
            c.Property(static x => x.SubjectTaxId).HasColumnName("cert_tax_id").HasMaxLength(32);
            c.Property(static x => x.IssuerName).HasColumnName("cert_issuer").HasMaxLength(256);
            c.Property(static x => x.SerialNumber).HasColumnName("cert_serial").HasMaxLength(128);
            c.Property(static x => x.ValidFrom).HasColumnName("cert_valid_from");
            c.Property(static x => x.ValidTo).HasColumnName("cert_valid_to");
        });

        builder.HasOne(static s => s.User)
            .WithMany()
            .HasForeignKey(static s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static s => s.ActedForUser)
            .WithMany()
            .HasForeignKey(static s => s.ActedForUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <summary>
    /// Maps the columns of a <see cref="StoredFile"/> complex property.
    /// </summary>
    /// <param name="file">The complex property builder.</param>
    private static void ConfigureFile(ComplexPropertyBuilder<StoredFile> file)
    {
        file.Property(static f => f.FileName).HasColumnName("file_name").HasMaxLength(StoredFile.FileNameMaxLength);
        file.Property(static f => f.ContentType).HasColumnName("file_content_type").HasMaxLength(StoredFile.ContentTypeMaxLength);
        file.Property(static f => f.Size).HasColumnName("file_size");
        file.Property(static f => f.Sha256).HasColumnName("file_sha256").HasMaxLength(64).IsFixedLength();
        file.Property(static f => f.StorageKey).HasColumnName("file_storage_key").HasMaxLength(StoredFile.StorageKeyMaxLength);
        file.Ignore(static f => f.IsPdf);
    }
}
