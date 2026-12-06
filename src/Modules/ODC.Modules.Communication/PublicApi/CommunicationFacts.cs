using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Contracts.Services;
using ODC.Modules.Communication.News.Persistence;
using ODC.Modules.Organizations.Contracts.Dtos;
using ODC.Modules.Organizations.Contracts.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Communication.PublicApi;

/// <summary>
/// The Communication module's answers to other modules about the chats and news of the organization of the scope: what
/// a notification tells of a chat message or a reply, and how many news and chats there are (the card of the
/// organization).
/// </summary>
/// <param name="db">The organization's database.</param>
internal sealed class CommunicationFacts(OrganizationDbContext db) : ICommunicationFacts, IOrganizationContent
{
    /// <inheritdoc />
    public async Task<ChatMessageFactsDto?> GetChatMessageAsync(Guid chatId, Guid authorId, Guid messageId, CancellationToken cancellationToken)
    {
        var chat = await db.Chats.Where(c => c.Id == chatId).Select(static c => new { c.Title }).FirstOrDefaultAsync(cancellationToken);
        var text = await db.ChatMessages.Where(m => m.Id == messageId).Select(static m => m.Text).FirstOrDefaultAsync(cancellationToken);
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

        var members = await db.ChatMembers.Where(m => m.ChatId == chatId).Select(static m => m.UserId).ToListAsync(cancellationToken);
        return new ChatMessageFactsDto(title, text, members);
    }

    /// <inheritdoc />
    public async Task<NewsReplyFactsDto?> GetNewsReplyAsync(Guid articleId, Guid commentId, CancellationToken cancellationToken)
    {
        var article = await db.NewsArticles.Where(a => a.Id == articleId).Select(static a => new { a.Title, a.Slug }).FirstOrDefaultAsync(cancellationToken);
        var body = await db.NewsComments.Where(c => c.Id == commentId).Select(static c => c.Body).FirstOrDefaultAsync(cancellationToken);
        return article is null || body is null ? null : new NewsReplyFactsDto(article.Title, article.Slug, body);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContentCountDto>> CountAsync(CancellationToken cancellationToken)
        =>
        [
            new ContentCountDto(ContentKinds.News, await db.NewsArticles.CountAsync(cancellationToken)),
            new ContentCountDto(ContentKinds.Chats, await db.Chats.CountAsync(cancellationToken)),
        ];
}
