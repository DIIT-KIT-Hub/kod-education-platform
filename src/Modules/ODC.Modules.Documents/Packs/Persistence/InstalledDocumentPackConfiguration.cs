using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Documents.Packs.Persistence;

/// <summary>
/// Maps the installations of the packs. The created types and the route are kept by their identifiers alone: the
/// organization may delete them, and the row still tells what was created.
/// </summary>
internal sealed class InstalledDocumentPackConfiguration : IEntityTypeConfiguration<InstalledDocumentPack>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<InstalledDocumentPack> builder)
    {
        builder.ToTable("installed_document_packs", static table =>
        {
            table.HasCheckConstraint("ck_installed_document_packs_version", "pack_version > 0");
            table.HasCheckConstraint("ck_installed_document_packs_types", "jsonb_typeof(types) = 'array'");
        });
        builder.Property(static p => p.PackId).HasMaxLength(InstalledDocumentPack.PackIdMaxLength);
        builder.Property(static p => p.Types).HasJsonList();
        builder.Property(static p => p.RouteId).HasComment("saved_routes.id, not a foreign key: the route may be deleted later");
        builder.HasIndex(static p => new { p.PackId, p.InstalledAt });

        builder.HasOne<Member>().WithMany().HasForeignKey(static p => p.InstalledById).OnDelete(DeleteBehavior.Restrict);
    }
}
