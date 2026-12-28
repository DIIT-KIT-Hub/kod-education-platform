using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.PublicApi;

/// <summary>
/// The Communication module's answers to other modules about the chats of the organization of the scope: what a
/// notification tells of a chat message, and how many chats there are (the card of the organization).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audience">Who hears of a chat's changes.</param>
internal sealed class CommunicationFacts(OrganizationDbContext db, ChatAudience audience) : ICommunicationFacts, IOrganizationContent
{
    /// <inheritdoc />
    public async Task<ChatMessageFactsDto?> GetChatMessageAsync(Guid chatId, Guid authorId, Guid messageId, CancellationToken cancellationToken)
    {
        var chat = await db.Chats.Where(c => c.Id == chatId).Select(static c => new { c.Title }).FirstOrDefaultAsync(cancellationToken);
        var text = await FindTextAsync(chatId, messageId, cancellationToken);
        if (chat is null || text is null)
        {
            return null;
        }

        var title = chat.Title;
        if (title is null)
        {
            // A one-to-one chat is called after the person who writes.
            var author = await db.Members
                .Where(u => u.Id == authorId)
                .Select(static u => new { u.LastName, u.FirstName, u.MiddleName })
                .FirstAsync(cancellationToken);
            title = author.MiddleName is null ? $"{author.LastName} {author.FirstName}" : $"{author.LastName} {author.FirstName} {author.MiddleName}";
        }

        return new ChatMessageFactsDto(title, text, await audience.GetAsync(chatId, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<ChatQuotationFactsDto?> GetChatQuotationAsync(Guid chatId, Guid messageId, CancellationToken cancellationToken)
    {
        if (await FindTextAsync(chatId, messageId, cancellationToken) is not { } text)
        {
            return null;
        }

        // The one rule of who hears of a chat: whoever it leaves out reads nothing written into the chat since.
        return new ChatQuotationFactsDto(text, await audience.GetAsync(chatId, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContentCountDto>> CountAsync(CancellationToken cancellationToken)
        => [new ContentCountDto(ContentKind.Chats, await db.Chats.CountAsync(cancellationToken))];

    /// <summary>
    /// Reads the text of a message of a chat as it is now.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The visible text (empty of a deleted message or one of files alone), or <see langword="null"/> when the
    /// message is gone or is not of that chat.</returns>
    private Task<string?> FindTextAsync(Guid chatId, Guid messageId, CancellationToken cancellationToken)
        => db.ChatMessages.Where(m => m.Id == messageId && m.ChatId == chatId).Select(static m => m.Text).FirstOrDefaultAsync(cancellationToken);
}
