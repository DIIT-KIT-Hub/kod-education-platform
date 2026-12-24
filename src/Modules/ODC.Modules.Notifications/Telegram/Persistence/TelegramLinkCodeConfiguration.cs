using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Telegram.Persistence;

/// <summary>
/// Maps <see cref="TelegramLinkCode"/>: at most one per account, so the table never outgrows the accounts.
/// </summary>
internal sealed class TelegramLinkCodeConfiguration : IEntityTypeConfiguration<TelegramLinkCode>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TelegramLinkCode> builder)
    {
        builder.ToTable("telegram_link_codes");
        builder.HasKey(static c => c.UserId);
        builder.Property(static c => c.UserId).ValueGeneratedNever();
        builder.Property(static c => c.CodeHash).HasMaxLength(TelegramLinkCode.HashLength);
        builder.Property(static c => c.StampFingerprint).HasMaxLength(TelegramLinkCode.StampMaxLength);
        builder.HasIndex(static c => c.CodeHash).IsUnique();
        builder.HasOne<User>().WithOne().HasForeignKey<TelegramLinkCode>(static c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
