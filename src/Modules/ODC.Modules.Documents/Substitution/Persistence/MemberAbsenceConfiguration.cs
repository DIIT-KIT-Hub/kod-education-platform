using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Substitution.Domain;

namespace ODC.Modules.Documents.Substitution.Persistence;

/// <summary>
/// Maps the absences of members.
/// </summary>
internal sealed class MemberAbsenceConfiguration : IEntityTypeConfiguration<MemberAbsence>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MemberAbsence> builder)
    {
        builder.ToTable("member_absences", static table =>
        {
            table.HasCheckConstraint("ck_member_absences_days", "ends_on >= starts_on");
            table.HasCheckConstraint("ck_member_absences_substitute", "substitute_id <> member_id");
        });
        builder.Property(static a => a.Note).HasMaxLength(MemberAbsence.NoteMaxLength);

        // The absences of a person, and those a person stands in for: the overlaps, and who acts for whom today.
        builder.HasIndex(static a => new { a.MemberId, a.EndsOn }).HasFilter("ended_at IS NULL").HasDatabaseName("ix_member_absences_member_id_ends_on_open");
        builder.HasIndex(static a => new { a.SubstituteId, a.EndsOn }).HasFilter("ended_at IS NULL").HasDatabaseName("ix_member_absences_substitute_id_ends_on_open");

        // What the background work still has to tell.
        builder.HasIndex(static a => a.StartsOn).HasFilter("settled_at IS NULL").HasDatabaseName("ix_member_absences_starts_on_unsettled");

        builder.HasOne(static a => a.Member)
            .WithMany()
            .HasForeignKey(static a => a.MemberId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static a => a.Substitute)
            .WithMany()
            .HasForeignKey(static a => a.SubstituteId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
