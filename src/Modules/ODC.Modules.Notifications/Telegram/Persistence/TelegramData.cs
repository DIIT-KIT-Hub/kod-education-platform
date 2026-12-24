using Microsoft.EntityFrameworkCore;
using ODC.Modules.Notifications.Telegram.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.Telegram.Persistence;

/// <summary>
/// The sets of the Telegram channel (internal: no other module reads them).
/// </summary>
internal static class TelegramData
{
    extension(MasterDbContext db)
    {
        /// <summary>
        /// Gets the linked chats.
        /// </summary>
        public DbSet<TelegramLink> TelegramLinks => db.Set<TelegramLink>();

        /// <summary>
        /// Gets the codes that link a chat.
        /// </summary>
        public DbSet<TelegramLinkCode> TelegramLinkCodes => db.Set<TelegramLinkCode>();

        /// <summary>
        /// Gets how far the commands of the bot are read.
        /// </summary>
        public DbSet<TelegramBot> TelegramBots => db.Set<TelegramBot>();
    }
}
