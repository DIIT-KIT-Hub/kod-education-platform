using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Identity.Profile.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Identity.Profile.Persistence;

/// <summary>
/// Maps <see cref="UserPalette"/>: at most one palette per account and theme.
/// </summary>
internal sealed class UserPaletteConfiguration : IEntityTypeConfiguration<UserPalette>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<UserPalette> builder)
    {
        builder.ToTable("user_palettes", static table =>
        {
            foreach (var column in (string[])["accent", "background", "surface", "text_color"])
            {
                table.HasCheckConstraint($"ck_user_palettes_{column}", $"{column} ~ '^#[0-9a-f]{{6}}$'");
            }
        });
        builder.HasKey(static p => new { p.UserId, p.Theme });
        builder.Property(static p => p.Theme).HasConversion<string>().HasMaxLength(8);
        builder.Property(static p => p.Accent).HasMaxLength(UserPalette.ColorLength);
        builder.Property(static p => p.Background).HasMaxLength(UserPalette.ColorLength);
        builder.Property(static p => p.Surface).HasMaxLength(UserPalette.ColorLength);
        builder.Property(static p => p.TextColor).HasMaxLength(UserPalette.ColorLength);
        builder.HasOne<User>().WithMany().HasForeignKey(static p => p.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
