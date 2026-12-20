using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Communication.Chats.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Communication.UnitTests.Chats;

/// <summary>
/// Two requests at once on the real PostgreSQL (the in-memory provider has no unique indexes, transactions or
/// <c>xmin</c>, so it would pass any of these): a unique index lets exactly one of them win, and a row changed meanwhile
/// refuses the second save, which the slices read again and retry.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class ChatConcurrencyTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_people_opening_their_direct_chat_at_once_leave_exactly_one()
    {
        database.Reset();
        var (first, second) = await PairAsync();
        var now = DateTimeOffset.UtcNow;

        var outcomes = await Task.WhenAll(
            SaveAsync(db => db.Chats.Add(Chat.Direct(first, second, now))),
            SaveAsync(db => db.Chats.Add(Chat.Direct(second, first, now))));

        Assert.Single(outcomes, static o => o is null);
        var lost = Assert.IsType<DbUpdateException>(Assert.Single(outcomes, static o => o is not null), exactMatch: false);
        Assert.True(DatabaseErrors.IsUniqueViolation(lost));
        await using var check = new OrganizationDbContext(database.OrganizationOptions);
        Assert.Equal(1, await check.Chats.CountAsync(c => c.DirectKey == Chat.DirectKeyOf(first, second), Token));
    }

    [Fact]
    public async Task Two_messages_sent_at_once_cannot_take_the_same_number()
    {
        database.Reset();
        var (first, second) = await PairAsync();
        var chat = Chat.Direct(first, second, DateTimeOffset.UtcNow);
        await using (var setup = new OrganizationDbContext(database.OrganizationOptions))
        {
            setup.Chats.Add(chat);
            await setup.SaveChangesAsync(Token);
        }

        await using var mine = new OrganizationDbContext(database.OrganizationOptions);
        await using var theirs = new OrganizationDbContext(database.OrganizationOptions);
        var myChat = await mine.Chats.SingleAsync(c => c.Id == chat.Id, Token);
        var theirChat = await theirs.Chats.SingleAsync(c => c.Id == chat.Id, Token);
        mine.ChatMessages.Add(new ChatMessage(chat.Id, myChat.NextSequence(DateTimeOffset.UtcNow), first, Guid.NewGuid(), "<p>Перше</p>", "Перше", []));
        theirs.ChatMessages.Add(new ChatMessage(chat.Id, theirChat.NextSequence(DateTimeOffset.UtcNow), second, Guid.NewGuid(), "<p>Друге</p>", "Друге", []));

        // The second save fails on the chat's version or on the number its message took; either way the slices number
        // the message again (ChatService.IsNumberTaken).
        await mine.SaveChangesAsync(Token);
        var lost = await Assert.ThrowsAnyAsync<DbUpdateException>(() => theirs.SaveChangesAsync(Token));
        Assert.True(ChatService.IsNumberTaken(lost));

        await using var check = new OrganizationDbContext(database.OrganizationOptions);
        Assert.Equal([1L], await check.ChatMessages.Where(m => m.ChatId == chat.Id).Select(static m => m.Sequence).ToListAsync(Token));
        Assert.Equal(1, (await check.Chats.SingleAsync(c => c.Id == chat.Id, Token)).LastSequence);

        // The name the retry looks for is the index's.
        var numbers = check.Model.FindEntityType(typeof(ChatMessage))!.GetIndexes()
            .Single(static i => i.Properties.Select(static p => p.Name).SequenceEqual([nameof(ChatMessage.ChatId), nameof(ChatMessage.Sequence)]));
        Assert.Equal(ChatService.SequenceIndex, numbers.GetDatabaseName());
    }

    [Fact]
    public async Task A_resend_of_one_message_at_once_lands_once()
    {
        database.Reset();
        var (first, second) = await PairAsync();
        var chat = Chat.Direct(first, second, DateTimeOffset.UtcNow);
        await using (var setup = new OrganizationDbContext(database.OrganizationOptions))
        {
            setup.Chats.Add(chat);
            await setup.SaveChangesAsync(Token);
        }

        // The same message (one client identifier) sent twice: the numbers differ, the unique index refuses the copy.
        var clientId = Guid.NewGuid();
        await using (var db = new OrganizationDbContext(database.OrganizationOptions))
        {
            var loaded = await db.Chats.SingleAsync(c => c.Id == chat.Id, Token);
            db.ChatMessages.Add(new ChatMessage(chat.Id, loaded.NextSequence(DateTimeOffset.UtcNow), first, clientId, "<p>Привіт</p>", "Привіт", []));
            await db.SaveChangesAsync(Token);
        }

        await using var again = new OrganizationDbContext(database.OrganizationOptions);
        var reloaded = await again.Chats.SingleAsync(c => c.Id == chat.Id, Token);
        again.ChatMessages.Add(new ChatMessage(chat.Id, reloaded.NextSequence(DateTimeOffset.UtcNow), first, clientId, "<p>Привіт</p>", "Привіт", []));
        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => again.SaveChangesAsync(Token));
        Assert.True(DatabaseErrors.IsUniqueViolation(refused));
    }

    /// <summary>
    /// Adds two members of the organization.
    /// </summary>
    /// <returns>Their identifiers.</returns>
    private async Task<(Guid First, Guid Second)> PairAsync()
    {
        await using var db = new OrganizationDbContext(database.OrganizationOptions);
        var first = new Member(new MemberProfile(Guid.CreateVersion7(), $"{Guid.NewGuid():N}@example.com", "Перша", "Особа", null, null, null, true, false, null));
        var second = new Member(new MemberProfile(Guid.CreateVersion7(), $"{Guid.NewGuid():N}@example.com", "Друга", "Особа", null, null, null, true, false, null));
        db.Members.AddRange(first, second);
        await db.SaveChangesAsync(Token);
        return (first.Id, second.Id);
    }

    /// <summary>
    /// Makes a change in a context of its own and saves it.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>The failure of the save, or null.</returns>
    private async Task<Exception?> SaveAsync(Action<OrganizationDbContext> change)
    {
        await using var db = new OrganizationDbContext(database.OrganizationOptions);
        change(db);
        try
        {
            await db.SaveChangesAsync(Token);
            return null;
        }
        catch (DbUpdateException exception)
        {
            return exception;
        }
    }
}
