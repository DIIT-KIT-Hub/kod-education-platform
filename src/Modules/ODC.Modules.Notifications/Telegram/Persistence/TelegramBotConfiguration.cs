using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Notifications.Telegram.Domain;

namespace ODC.Modules.Notifications.Telegram.Persistence;

/// <summary>
/// Maps <see cref="TelegramBot"/>.
/// </summary>
internal sealed class TelegramBotConfiguration : IEntityTypeConfiguration<TelegramBot>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<TelegramBot> builder)
    {
        builder.ToTable("telegram_bots");
        builder.HasKey(static b => b.BotId);
        builder.Property(static b => b.BotId).ValueGeneratedNever();
    }
}
