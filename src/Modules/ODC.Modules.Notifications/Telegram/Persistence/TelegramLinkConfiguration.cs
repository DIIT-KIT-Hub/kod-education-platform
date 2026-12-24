using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Notifications.Telegram.Persistence;

/// <summary>
/// Maps <see cref="TelegramLink"/>.
/// </summary>
internal sealed class TelegramLinkConfiguration : IEntityTypeConfiguration<TelegramLink>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TelegramLink> builder)
    {
        builder.ToTable("telegram_links");
        builder.HasKey(static l => l.UserId);
        builder.Property(static l => l.UserId).ValueGeneratedNever();
        builder.HasIndex(static l => l.ChatId).IsUnique();
        builder.HasOne<User>().WithOne().HasForeignKey<TelegramLink>(static l => l.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
