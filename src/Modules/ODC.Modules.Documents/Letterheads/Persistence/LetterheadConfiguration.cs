using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Documents.Letterheads.Domain;

namespace ODC.Modules.Documents.Letterheads.Persistence;

/// <summary>
/// Maps the letterheads.
/// </summary>
internal sealed class LetterheadConfiguration : IEntityTypeConfiguration<Letterhead>
{
    /// <summary>
    /// The unique index of the names.
    /// </summary>
    public const string NameIndex = "ix_letterheads_name";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Letterhead> builder)
    {
        builder.ToTable("letterheads", static table =>
        {
            table.HasCheckConstraint("ck_letterheads_name", "btrim(name::text) <> ''");
            table.HasCheckConstraint("ck_letterheads_kind_name", "(kind = 'Specific') = (kind_name IS NOT NULL)");
        });
        builder.Property(static l => l.Name).HasMaxLength(Letterhead.NameMaxLength).HasColumnType("citext");
        builder.Property(static l => l.HigherBody).HasMaxLength(Letterhead.LongMaxLength);
        builder.Property(static l => l.FullName).HasMaxLength(Letterhead.LongMaxLength);
        builder.Property(static l => l.ShortName).HasMaxLength(Letterhead.ShortMaxLength);
        builder.Property(static l => l.Unit).HasMaxLength(Letterhead.UnitMaxLength);
        builder.Property(static l => l.KindName).HasMaxLength(Letterhead.KindNameMaxLength);
        builder.Property(static l => l.Address).HasMaxLength(Letterhead.LongMaxLength);
        builder.Property(static l => l.Phone).HasMaxLength(Letterhead.ShortMaxLength);
        builder.Property(static l => l.Email).HasMaxLength(Letterhead.ShortMaxLength);
        builder.Property(static l => l.Website).HasMaxLength(Letterhead.ShortMaxLength);

        // PostgreSQL "xmin" system column as the optimistic concurrency token.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasIndex(static l => l.Name).IsUnique().HasDatabaseName(NameIndex);
    }
}
