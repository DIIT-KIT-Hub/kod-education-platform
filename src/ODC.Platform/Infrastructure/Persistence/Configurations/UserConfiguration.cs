using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="User"/> and the Identity user tables.
/// </summary>
internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", static table => table.HasCheckConstraint("ck_users_tax_number", $"tax_number ~ '^[0-9]{{{TaxNumber.Length}}}$'"));
        ModelRules.UpdatedInPlace(builder, 90);

        builder.Property(static u => u.Email).HasMaxLength(User.EmailMaxLength).HasColumnType("citext");
        builder.Property(static u => u.UserName).HasMaxLength(User.EmailMaxLength);
        builder.Property(static u => u.LastName).HasMaxLength(User.NamePartMaxLength).HasColumnType("citext");
        builder.Property(static u => u.FirstName).HasMaxLength(User.NamePartMaxLength).HasColumnType("citext");
        builder.Property(static u => u.MiddleName).HasMaxLength(User.NamePartMaxLength).HasColumnType("citext");
        builder.Property(static u => u.TaxNumber).HasMaxLength(TaxNumber.Length);
        builder.Property(static u => u.PhoneNumber).HasMaxLength(32);
        builder.Property(static u => u.Language).HasMaxLength(8);

        builder.Ignore(static u => u.FullName);
        builder.Ignore(static u => u.ShortName);

        builder.HasIndex(static u => new { u.LastName, u.FirstName });

        // The address is the sign-in name, one account each (RequireUniqueEmail): the database says so too.
        builder.HasIndex(static u => u.NormalizedEmail).IsUnique();

        // One account per confirmed taxpayer number: the number a certificate carries names exactly one signer (review
        // C1), the one whose owner signed the cabinet's statement of the number with it (reviews R2-V01, R2-W03: no
        // document signature binds it). An unconfirmed number may repeat, so typing a number tells an
        // administrator nothing of the accounts of other organizations, and nobody occupies another person's number
        // (review R2-Q01).
        builder.HasIndex(static u => u.TaxNumber, User.TaxNumberIndex).HasDatabaseName(User.TaxNumberIndex);
        builder.HasIndex(static u => u.TaxNumber, User.ConfirmedTaxNumberIndex)
            .IsUnique()
            .HasFilter("tax_number_confirmed_at IS NOT NULL")
            .HasDatabaseName(User.ConfirmedTaxNumberIndex);

        // The Identity indexes (EmailIndex, UserNameIndex) in the snake_case style of the database.
        builder.HasIndex(static u => u.NormalizedEmail).HasDatabaseName("ix_users_normalized_email");
        builder.HasIndex(static u => u.NormalizedUserName).HasDatabaseName("ix_users_normalized_user_name");

        builder.HasOne<MediaFile>()
            .WithMany()
            .HasForeignKey(static u => u.PhotoId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
