using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Domain;

namespace ODC.Modules.Documents.SavedRoutes.Persistence;

/// <summary>
/// Maps the saved routes.
/// </summary>
internal sealed class SavedRouteConfiguration : IEntityTypeConfiguration<SavedRoute>, IEntityTypeConfiguration<SavedRouteSigner>
{
    /// <summary>
    /// The unique index of the names of one person's personal routes.
    /// </summary>
    public const string PersonalNameIndex = "ix_saved_routes_owner_id_name_personal";

    /// <summary>
    /// The unique index of the names of the organization's shared routes.
    /// </summary>
    public const string SharedNameIndex = "ix_saved_routes_name_shared";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SavedRoute> builder)
    {
        builder.ToTable("saved_routes", static table => table.HasCheckConstraint("ck_saved_routes_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'"));
        builder.Property(static r => r.Name).HasMaxLength(SavedRoute.NameMaxLength).HasColumnType("citext");
        builder.Property(static r => r.SignatureLevel).HasMaxLength(SignatureChain.LevelMaxLength);
        builder.Property(static r => r.SignatureInternational).HasDefaultValue(false);

        builder.Property(static r => r.ConditionalStages).HasJsonList();
        builder.Property(static r => r.ForTypeId).HasComment("The type of documents the route is written for; no foreign key: document_types.default_route_id points here already.");

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static r => new { r.OwnerId, r.Name }).IsUnique().HasFilter("NOT is_shared").HasDatabaseName(PersonalNameIndex);
        builder.HasIndex(static r => r.Name).IsUnique().HasFilter("is_shared").HasDatabaseName(SharedNameIndex);

        builder.HasOne(static r => r.Owner)
            .WithMany()
            .HasForeignKey(static r => r.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(static r => r.Signers)
            .WithOne()
            .HasForeignKey(static s => s.RouteId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SavedRouteSigner> builder)
    {
        // The person is no foreign key on purpose (SavedRouteSigner).
        builder.ToTable("saved_route_signers", static table =>
        {
            table.HasCheckConstraint("ck_saved_route_signers_stage", "stage >= 1");
            table.HasCheckConstraint("ck_saved_route_signers_days_limit", "days_limit BETWEEN 1 AND 365");
            table.HasCheckConstraint(
                "ck_saved_route_signers_source",
                "(source_kind = 'Person' AND source_id IS NULL AND role_id IS NULL) OR (source_kind = 'Position' AND source_id IS NOT NULL AND role_id IS NOT NULL) OR (source_kind = 'Group' AND source_id IS NOT NULL AND role_id IS NULL)");
        });
        builder.HasIndex(static s => new { s.RouteId, s.Order }).IsUnique();
        builder.Property(static s => s.SourceName).HasMaxLength(RouteAddress.NameMaxLength);
        builder.Property(static s => s.SourceKind).HasDefaultValue(RouteSourceKind.Person);

        // Whether a group is still named by a saved route.
        builder.HasIndex(static s => s.SourceId).HasFilter("source_id IS NOT NULL").HasDatabaseName("ix_saved_route_signers_source_id");
        builder.Property(static s => s.UserId).HasComment("The participant's account; no foreign key: a person of another organization may have no copy in members yet.");
    }
}
