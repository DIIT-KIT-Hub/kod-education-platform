using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.Chats.Persistence;

/// <summary>
/// The Communication module's sets of the database contexts (internal: no other module reads them).
/// </summary>
internal static class ChatsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the chats.
        /// </summary>
        public DbSet<Chat> Chats => db.Set<Chat>();

        /// <summary>
        /// Gets the members of the chats.
        /// </summary>
        public DbSet<ChatMember> ChatMembers => db.Set<ChatMember>();

        /// <summary>
        /// Gets the messages of the chats.
        /// </summary>
        public DbSet<ChatMessage> ChatMessages => db.Set<ChatMessage>();

        /// <summary>
        /// Gets the files of the messages.
        /// </summary>
        public DbSet<ChatAttachment> ChatAttachments => db.Set<ChatAttachment>();

        /// <summary>
        /// Gets the reactions to the messages.
        /// </summary>
        public DbSet<ChatReaction> ChatReactions => db.Set<ChatReaction>();

        /// <summary>
        /// Gets the messages people deleted for themselves.
        /// </summary>
        public DbSet<HiddenChatMessage> HiddenChatMessages => db.Set<HiddenChatMessage>();
    }
}
