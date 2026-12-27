using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Appeals.Domain;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Appeals.Persistence;

/// <summary>
/// Maps the citizens' appeals with their timeline, received documents and marks of the reminders, the topics and the days
/// nobody works.
/// </summary>
internal sealed class AppealConfiguration :
    IEntityTypeConfiguration<Appeal>,
    IEntityTypeConfiguration<AppealAction>,
    IEntityTypeConfiguration<AppealFile>,
    IEntityTypeConfiguration<AppealNotice>,
    IEntityTypeConfiguration<AppealTopic>,
    IEntityTypeConfiguration<NonWorkingDay>
{
    /// <summary>
    /// The unique index of the registration indexes.
    /// </summary>
    public const string IndexIndex = "ix_appeals_registration_index";

    /// <summary>
    /// The unique index of the names of topics.
    /// </summary>
    public const string TopicNameIndex = "ix_appeal_topics_name";

    /// <summary>
    /// The unique index of the days nobody works.
    /// </summary>
    public const string DayIndex = "ix_non_working_days_day";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Appeal> builder)
    {
        builder.ToTable("appeals", static table =>
        {
            table.HasCheckConstraint("ck_appeals_closed", "(state IN ('Redirected', 'NotConsidered', 'Closed', 'Returned')) = (closed_at IS NOT NULL)");
            table.HasCheckConstraint("ck_appeals_returned", "(state = 'Returned') = (returned_on IS NOT NULL AND return_reason IS NOT NULL)");
            table.HasCheckConstraint("ck_appeals_applicant", "is_anonymous OR erased_at IS NOT NULL OR applicant_name IS NOT NULL");
            table.HasCheckConstraint("ck_appeals_erased", "erased_at IS NULL OR (closed_at IS NOT NULL AND applicant_name IS NULL AND applicant_key IS NULL AND applicant_address IS NULL AND applicant_phone IS NULL AND applicant_email IS NULL AND social_category IS NULL AND summary IS NULL)");
        });
        builder.Property(static a => a.Index).HasColumnName("registration_index").HasMaxLength(Document.RegistrationNumberMaxLength);
        builder.Property(static a => a.ApplicantName).HasMaxLength(Appeal.NameMaxLength);
        builder.Property(static a => a.ApplicantKey).HasMaxLength(Appeal.NameMaxLength);
        builder.Property(static a => a.ApplicantAddress).HasMaxLength(Appeal.AddressMaxLength);
        builder.Property(static a => a.ApplicantPhone).HasMaxLength(Appeal.PhoneMaxLength);
        builder.Property(static a => a.ApplicantEmail).HasMaxLength(Appeal.EmailMaxLength);
        builder.Property(static a => a.SocialCategory).HasMaxLength(Appeal.CategoryMaxLength);
        builder.Property(static a => a.Subject).HasMaxLength(Appeal.SubjectMaxLength);
        builder.Property(static a => a.Summary).HasMaxLength(Appeal.SummaryMaxLength);
        builder.Property(static a => a.ForwardedBy).HasMaxLength(Appeal.BodyMaxLength);
        builder.Property(static a => a.ForwardedNumber).HasMaxLength(Appeal.NumberMaxLength);
        builder.Property(static a => a.RedirectedTo).HasMaxLength(Appeal.BodyMaxLength);
        builder.Property(static a => a.ExtensionDecidedBy).HasMaxLength(Appeal.DecidedByMaxLength);
        builder.Property(static a => a.SetAsideDecidedBy).HasMaxLength(Appeal.DecidedByMaxLength);
        builder.Ignore(static a => a.IsOpen);
        builder.Ignore(static a => a.IsInTime);
        builder.Ignore(static a => a.IsExtendable);
        builder.Ignore(static a => a.ReturnBy);
        builder.Ignore(static a => a.LastNoticeDay);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static a => a.Index).IsUnique().HasDatabaseName(IndexIndex);

        // The lists, each with the newest first, the overdue ones and the reminders.
        builder.HasIndex(static a => a.RegisteredOn);
        builder.HasIndex(static a => new { a.State, a.DueAt });
        builder.HasIndex(static a => new { a.ExecutorId, a.State });
        builder.HasIndex(static a => new { a.ResponsibleUnitId, a.RegisteredOn });
        builder.HasIndex(static a => new { a.RegistrationUnitId, a.RegisteredOn });

        // An earlier appeal of the same person.
        builder.HasIndex(static a => new { a.ApplicantKey, a.RegisteredOn });

        // Whose applicants it is time to erase.
        builder.HasIndex(static a => a.ClosedAt).HasFilter("erased_at IS NULL AND closed_at IS NOT NULL");

        // The search by a part of the index, the subject or the name reads these, not the table.
        builder.HasIndex(static a => a.Index, "ix_appeals_registration_index_trgm").HasDatabaseName("ix_appeals_registration_index_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static a => a.Subject, "ix_appeals_subject_trgm").HasDatabaseName("ix_appeals_subject_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(static a => a.ApplicantName, "ix_appeals_applicant_name_trgm").HasDatabaseName("ix_appeals_applicant_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");

        builder.HasOne<RegistrationJournal>()
            .WithMany()
            .HasForeignKey(static a => a.JournalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<AppealTopic>()
            .WithMany()
            .HasForeignKey(static a => a.TopicId)
            .OnDelete(DeleteBehavior.Restrict);

        // An appeal is never deleted, only its applicant is erased.
        builder.HasOne<Appeal>()
            .WithMany()
            .HasForeignKey(static a => a.PreviousAppealId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationUnit>()
            .WithMany()
            .HasForeignKey(static a => a.RegistrationUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<OrganizationUnit>()
            .WithMany()
            .HasForeignKey(static a => a.ResponsibleUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static a => a.RegisteredById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static a => a.ExecutorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static a => a.AssignedById)
            .OnDelete(DeleteBehavior.Restrict);

        // A document destroyed when its storage period ends leaves the appeal, which keeps the day of the answer.
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static a => a.AnswerDocumentId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(static a => a.Actions)
            .WithOne()
            .HasForeignKey(static a => a.AppealId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(static a => a.Files)
            .WithOne()
            .HasForeignKey(static f => f.AppealId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppealAction> builder)
    {
        builder.ToTable("appeal_actions");
        builder.Property(static a => a.Note).HasMaxLength(Appeal.NoteMaxLength);
        builder.HasIndex(static a => new { a.AppealId, a.At });

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static a => a.ActorId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppealFile> builder)
    {
        builder.ToTable("appeal_files");
        builder.HasIndex(static f => new { f.AppealId, f.DocumentId }).IsUnique();

        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static f => f.DocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static f => f.LinkedById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppealNotice> builder)
    {
        builder.ToTable("appeal_notices");

        // The marks left before there were several deadlines are of the answer.
        builder.Property(static n => n.Subject).HasDefaultValue(AppealDueSubject.Answer);

        // The claim of a reminder: the second server of a race is refused by it.
        builder.HasIndex(static n => new { n.AppealId, n.Subject, n.DueOn, n.Day }).IsUnique();

        builder.HasOne<Appeal>()
            .WithMany()
            .HasForeignKey(static n => n.AppealId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AppealTopic> builder)
    {
        builder.ToTable("appeal_topics", static table => table.HasCheckConstraint("ck_appeal_topics_name", "btrim(name::text) <> ''"));
        builder.Property(static t => t.Name).HasMaxLength(AppealTopic.NameMaxLength).HasColumnType("citext");
        builder.Property<uint>("Version").IsRowVersion();
        builder.HasIndex(static t => t.Name).IsUnique().HasDatabaseName(TopicNameIndex);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<NonWorkingDay> builder)
    {
        builder.ToTable("non_working_days");
        builder.Property(static d => d.Name).HasMaxLength(NonWorkingDay.NameMaxLength);
        builder.HasIndex(static d => d.Day).IsUnique().HasDatabaseName(DayIndex);
    }
}
