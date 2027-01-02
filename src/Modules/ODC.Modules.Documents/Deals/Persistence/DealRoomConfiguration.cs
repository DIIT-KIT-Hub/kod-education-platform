using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Deals.Persistence;

/// <summary>
/// Maps the deal rooms with their counterparties, people and events.
/// </summary>
internal sealed class DealRoomConfiguration :
    IEntityTypeConfiguration<DealRoom>,
    IEntityTypeConfiguration<DealRoomCounterparty>,
    IEntityTypeConfiguration<DealRoomMember>,
    IEntityTypeConfiguration<DealRoomEvent>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoom> builder)
    {
        builder.ToTable("deal_rooms", static table => table.HasCheckConstraint("ck_deal_rooms_closed", "(state = 'Open') = (closed_at IS NULL)"));
        builder.Property(static r => r.Name).HasMaxLength(DealRoom.NameMaxLength);
        builder.Property(static r => r.Description).HasMaxLength(DealRoom.DescriptionMaxLength);
        builder.Property(static r => r.ChatId).HasComment("The chat of the module Communication; no foreign key: the modules know no tables of each other.");

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        // The limit of the open rooms, and the rooms of the units whose deals a person keeps.
        builder.HasIndex(static r => r.State);
        builder.HasIndex(static r => new { r.OrganizationUnitId, r.State });

        builder.HasOne<OrganizationUnit>()
            .WithMany()
            .HasForeignKey(static r => r.OrganizationUnitId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Member>()
            .WithMany()
            .HasForeignKey(static r => r.CreatedById)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static r => r.Counterparties)
            .WithOne()
            .HasForeignKey(static c => c.RoomId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoomCounterparty> builder)
    {
        builder.ToTable("deal_room_counterparties");
        builder.HasIndex(static c => new { c.RoomId, c.CounterpartyId }).IsUnique();
        builder.HasIndex(static c => c.CounterpartyId);

        builder.HasOne(static c => c.Counterparty)
            .WithMany()
            .HasForeignKey(static c => c.CounterpartyId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoomMember> builder)
    {
        builder.ToTable("deal_room_members", static table => table.HasCheckConstraint("ck_deal_room_members_left", "left_at IS NULL OR left_at >= joined_at"));
        builder.HasKey(static m => new { m.RoomId, m.UserId });

        // The rooms a person is in now: where every list and the visibility of documents begin.
        builder.HasIndex(static m => new { m.UserId, m.RoomId }).HasFilter("left_at IS NULL");

        builder.HasOne<DealRoom>()
            .WithMany()
            .HasForeignKey(static m => m.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static m => m.User)
            .WithMany()
            .HasForeignKey(static m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static m => m.AdmittedBy)
            .WithMany()
            .HasForeignKey(static m => m.AdmittedById)
            .OnDelete(DeleteBehavior.Restrict);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<DealRoomEvent> builder)
    {
        builder.ToTable("deal_room_events");
        builder.Property(static e => e.Subject).HasMaxLength(DealRoomEvent.SubjectMaxLength);

        // The timeline, the newest first.
        builder.HasIndex(static e => new { e.RoomId, e.Moment });

        builder.HasOne<DealRoom>()
            .WithMany()
            .HasForeignKey(static e => e.RoomId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(static e => e.Actor)
            .WithMany()
            .HasForeignKey(static e => e.ActorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(static e => e.Person)
            .WithMany()
            .HasForeignKey(static e => e.PersonId)
            .OnDelete(DeleteBehavior.Restrict);

        // The line outlives a deleted or destroyed document and names it no more.
        builder.HasOne<Document>()
            .WithMany()
            .HasForeignKey(static e => e.DocumentId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
