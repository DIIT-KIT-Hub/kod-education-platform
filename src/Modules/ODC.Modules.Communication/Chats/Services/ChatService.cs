using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Attachments.Services;
using ODC.Modules.Communication.Chats.Domain;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Persistence;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Chats.Services;

/// <summary>
/// The rules the chat slices share: membership, numbering, loading messages for a reader, changes of a group chat,
/// the files of messages and the space they take.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="catalog">The shared catalogs (who may use chats).</param>
/// <param name="organization">The organization of the request (attachment addresses stay inside it).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="attachmentStore">Checks and stores the files of messages.</param>
/// <param name="quota">Holds the space of uploads.</param>
/// <param name="events">Delivers changes to the members' pages.</param>
/// <param name="domainEvents">Raises what the user has seen (their notifications about it are done).</param>
/// <param name="timeProvider">The clock.</param>
/// <param name="participants">Admits chat members from other organizations.</param>
/// <param name="audience">Who hears of a chat's changes.</param>
internal sealed class ChatService(
    OrganizationDbContext db,
    Catalog catalog,
    OrganizationContext organization,
    ICurrentUser currentUser,
    AttachmentStore attachmentStore,
    StorageQuota quota,
    IChatEvents events,
    DomainEvents domainEvents,
    TimeProvider timeProvider,
    ExternalParticipants participants,
    ChatAudience audience)
{
    /// <summary>
    /// How many times a message is numbered again when another one took the number first.
    /// </summary>
    public const int SendAttempts = 5;

    /// <summary>
    /// The unique index of the message numbers of a chat.
    /// </summary>
    public const string SequenceIndex = "ix_chat_messages_chat_id_sequence";

    /// <summary>
    /// The storage folder of chat files.
    /// </summary>
    internal const string StorageCategory = "chats";

    /// <summary>
    /// Gets the current user when they may use chats.
    /// </summary>
    public Guid? Me => currentUser.Has(Permissions.Chats.Use) ? currentUser.Id : null;

    /// <summary>
    /// Gets how the chat files are added up: each stored file once, whoever's messages name it.
    /// </summary>
    private StoredSizes Kept => new(
        StorageArea.Chats,
        async (person, cancellationToken) => await db.ChatAttachments
            .Where(a => db.Set<ChatMessage>().Any(m => m.Id == a.MessageId && m.AuthorId == person))
            .Select(static a => new { a.StorageKey, a.Size })
            .Distinct()
            .SumAsync(static a => (long?)a.Size, cancellationToken) ?? 0,
        async cancellationToken => await db.ChatAttachments
            .Select(static a => new { a.StorageKey, a.Size })
            .Distinct()
            .SumAsync(static a => (long?)a.Size, cancellationToken) ?? 0);

    /// <summary>
    /// Builds the address of an attachment.
    /// </summary>
    /// <param name="organizationCode">The code of the chat's organization (the address stays inside it), or null.</param>
    /// <param name="chatId">The chat.</param>
    /// <param name="attachmentId">The attachment.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The address.</returns>
    public static string GetAttachmentUrl(string? organizationCode, Guid chatId, Guid attachmentId, bool thumbnail)
        => $"{(organizationCode is null ? string.Empty : $"/o/{organizationCode}")}{ApiRoutes.Root}/chats/{chatId}/attachments/{attachmentId}{(thumbnail ? "/thumb" : string.Empty)}";

    /// <summary>
    /// The error of a chat or message the current user cannot see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Чат не знайдено."));

    /// <summary>
    /// The error of a person who cannot be written to. It is the same whether they do not exist, may not chat or are nobody
    /// the current user may name, so the answer never tells which.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotToBeWritten() => Error.Validation(Texts.T("Цій людині не можна написати: обліковий запис заблоковано або чати для неї вимкнено."));

    /// <summary>
    /// The error of a change of a deal room's chat made in the chat: the room decides who is in it and what it is called.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error KeptByRoom() => Error.Validation(Texts.T("Це чат угоди: його назву й склад змінюють у самій угоді."));

    /// <summary>
    /// Whether a save lost the number of its message to another one sent at the same moment: the chat's row changed
    /// meanwhile (<c>xmin</c>), or the other message's row took the number first (PostgreSQL may insert the message
    /// before it checks the chat's version). Numbering the message again resolves both.
    /// </summary>
    /// <param name="exception">The failure.</param>
    /// <returns><see langword="true"/> when the message should be numbered again.</returns>
    public static bool IsNumberTaken(DbUpdateException exception)
        => exception is DbUpdateConcurrencyException || DatabaseErrors.IsUniqueViolation(exception, SequenceIndex);

    /// <summary>
    /// Refuses new messages in a one-to-one chat whose other person left the organization: it is history only until a
    /// member opens the conversation with them again. The chat of a closed deal room takes none either.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see langword="null"/> when messages may be sent.</returns>
    public async Task<Error?> CheckOpenAsync(Guid chatId, CancellationToken cancellationToken)
    {
        if (await db.Chats.AnyAsync(c => c.Id == chatId && c.IsClosed, cancellationToken))
        {
            return Error.Validation(Texts.T("Угоду закрито, тому писати в її чат не можна. Попереднє листування збережено."));
        }

        return await db.Chats.AnyAsync(c => c.Id == chatId && c.Kind == ChatKind.Direct && db.Set<ChatMember>().Count(m => m.ChatId == c.Id) < 2, cancellationToken)
            ? Error.Validation(Texts.T("Співрозмовник більше не працює в цій організації, тому написати йому не можна. Попереднє листування збережено."))
            : null;
    }

    /// <summary>
    /// Selects the active accounts that may use chats (role permissions and individual grants, minus denials).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public Task<IQueryable<Member>> GetChatUsersAsync(CancellationToken cancellationToken) => db.GetMembersWithAsync(catalog, Permissions.Chats.Use, cancellationToken);

    /// <summary>
    /// Checks that everyone may be added to a chat: people of the organization who may use chats, or people of other
    /// organizations who may use them in their own (their profiles are copied here).
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>An error, or <see langword="null"/> when all of them may chat.</returns>
    public async Task<Error?> CheckPeopleAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        if (ids.Count > Chat.MaxMembers)
        {
            return Error.Validation(Texts.T("У груповому чаті може бути не більше {0} учасників.", Chat.MaxMembers));
        }

        var allowed = await (await GetChatUsersAsync(cancellationToken)).Where(u => ids.Contains(u.Id)).Select(static u => u.Id).ToListAsync(cancellationToken);

        // Nobody admits themselves: a guest without the right to chat here gains none by naming themselves.
        var rest = ids.Except(allowed).ToList();
        if (rest.Count > 0)
        {
            rest = [.. rest.Except(await participants.IsEligibleAsync([.. rest.Where(id => id != Me)], Permissions.Chats.Use, cancellationToken))];
        }

        return rest.Count == 0 ? null : NotToBeWritten();
    }

    /// <summary>
    /// Selects the people who share a chat with somebody in this organization (somebody who left a chat shares it no more).
    /// They are all a guest finds here by a part of a name and all they may write to on their own.
    /// </summary>
    /// <param name="person">The person; they are among the result when they are in any chat.</param>
    /// <returns>The query of their identifiers.</returns>
    public IQueryable<Guid> GetCompanions(Guid person)
        => db.ChatMembers.Where(other => db.Set<ChatMember>().Any(mine => mine.ChatId == other.ChatId && mine.UserId == person)).Select(static other => other.UserId);

    /// <summary>
    /// Admits the people of other organizations among the new members of a chat (their participation and profile copies),
    /// once the change passed its rules and right before it is saved. Nobody admits themselves.
    /// </summary>
    /// <param name="userIds">The new members.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task AdmitPeopleAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => participants.AdmitAsync([.. userIds.Where(id => id != Me)], Permissions.Chats.Use, cancellationToken);

    /// <summary>
    /// Lists the members of a chat (whether someone is in it; who is told of its changes is the audience's:
    /// <see cref="GetAudienceAsync"/>).
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The member identifiers (empty when the chat does not exist).</returns>
    public async Task<List<Guid>> GetMemberIdsAsync(Guid chatId, CancellationToken cancellationToken)
        => await db.ChatMembers.Where(m => m.ChatId == chatId).Select(static m => m.UserId).ToListAsync(cancellationToken);

    /// <summary>
    /// Lists the members who are told of a chat's changes (<see cref="ChatAudience"/>).
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="newcomers">The people the current request let in.</param>
    /// <returns>Their identifiers.</returns>
    public Task<List<Guid>> GetAudienceAsync(Guid chatId, CancellationToken cancellationToken, IReadOnlyCollection<Guid>? newcomers = null)
        => audience.GetAsync(chatId, cancellationToken, newcomers);

    /// <summary>
    /// Joins the full names of people for a system note.
    /// </summary>
    /// <param name="userIds">The people.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names, comma separated.</returns>
    public async Task<string> GetNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var names = await db.Members
            .Where(u => userIds.Contains(u.Id))
            .OrderBy(static u => u.LastName).ThenBy(static u => u.FirstName)
            .Select(static u => u.LastName + " " + u.FirstName)
            .ToListAsync(cancellationToken);
        return string.Join(", ", names);
    }

    /// <summary>
    /// Deletes a chat with its messages and files and tells its former members.
    /// </summary>
    /// <param name="chat">The tracked chat.</param>
    /// <param name="members">The members to tell.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    public async Task DeleteChatAsync(Chat chat, IReadOnlyCollection<Guid> members, CancellationToken cancellationToken)
    {
        var removed = await db.ChatAttachments.AsNoTracking().Where(a => a.ChatId == chat.Id).ToListAsync(cancellationToken);
        db.Chats.Remove(chat);

        // The notifications about the chat lead nowhere now.
        domainEvents.Raise(new ItemDeleted(chat.Id));
        await db.SaveChangesAsync(cancellationToken);
        await DeleteUnusedFilesAsync(removed, cancellationToken);
        events.ChatRemoved(members, chat.Id);
    }

    /// <summary>
    /// Finds a message the current user has already sent with a client identifier.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="authorId">The author.</param>
    /// <param name="clientId">The client identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message, or <see langword="null"/>.</returns>
    public async Task<ChatMessageDto?> FindSentMessageAsync(Guid chatId, Guid authorId, Guid clientId, CancellationToken cancellationToken)
    {
        var sent = await GetMessagesAsync(db.ChatMessages.Where(m => m.ChatId == chatId && m.AuthorId == authorId && m.ClientId == clientId), null, cancellationToken);
        return sent.Count > 0 ? sent[0] : null;
    }

    /// <summary>
    /// Changes a group chat and adds the system note about it, numbering the note again when another message took its
    /// number first; then tells the members. The chat of a deal room is refused (<see cref="KeptByRoom"/>).
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="change">Applies the change to the tracked chat and describes it; <see langword="null"/> when nothing changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The note, or nothing when nothing changed.</returns>
    public Task<Result<ChatMessageDto?>> UpdateChatAsync(Guid chatId, Func<Chat, Guid, Task<ChatChange?>> change, CancellationToken cancellationToken)
        => Me is { } me
            ? UpdateChatAsAsync(chatId, me, (chat, actor) => chat.DealRoomId is null ? change(chat, actor) : throw new DomainException(KeptByRoom().Message), cancellationToken)
            : Task.FromResult<Result<ChatMessageDto?>>(NotFound());

    /// <summary>
    /// Changes a group chat on behalf of one of its members (the current user, or a person the organization let go) and
    /// adds the system note about it; then tells the members.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="me">The member who acts.</param>
    /// <param name="change">Applies the change to the tracked chat and describes it; <see langword="null"/> when nothing changed.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The note, or nothing when nothing changed.</returns>
    public async Task<Result<ChatMessageDto?>> UpdateChatAsAsync(Guid chatId, Guid me, Func<Chat, Guid, Task<ChatChange?>> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        for (var attempt = 1; ; attempt++)
        {
            var chat = await db.Chats.Include(static c => c.Members).FirstOrDefaultAsync(c => c.Id == chatId, cancellationToken);
            if (chat?.MemberOf(me) is null)
            {
                return NotFound();
            }

            var before = chat.Members.Select(static m => m.UserId).ToList();
            ChatChange? described;
            try
            {
                described = await change(chat, me);
            }
            catch (DomainException exception)
            {
                return Error.Validation(exception.Message);
            }

            if (described is null)
            {
                return Result<ChatMessageDto?>.Success(null);
            }

            var note = new ChatMessage(chat.Id, chat.NextSequence(timeProvider.GetUtcNow()), me, described.Event, described.Details);
            db.ChatMessages.Add(note);
            chat.MemberOf(me)?.MarkRead(note.Sequence);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (attempt < SendAttempts && IsNumberTaken(exception))
            {
                db.DiscardChanges();
                continue;
            }

            var told = await GetAudienceAsync(chat.Id, cancellationToken, [.. chat.Members.Select(static m => m.UserId).Except(before)]);
            var dto = (await GetMessagesAsync(db.ChatMessages.Where(m => m.Id == note.Id), null, cancellationToken))[0];
            if (described.Removed.Count > 0)
            {
                events.ChatRemoved(described.Removed, chat.Id);
            }

            events.ChatChanged(told, chat.Id);
            events.MessageAdded(told, dto);
            return dto;
        }
    }

    /// <summary>
    /// Loads a message of the current user for a change.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="notOwn">The error when the message is someone else's.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked message with its attachments.</returns>
    public async Task<Result<ChatMessage>> GetOwnMessageAsync(Guid chatId, Guid messageId, string notOwn, CancellationToken cancellationToken)
    {
        if (Me is not { } me || !(await GetMemberIdsAsync(chatId, cancellationToken)).Contains(me))
        {
            return NotFound();
        }

        var message = await db.ChatMessages
            .Include(static m => m.Attachments)
            .FirstOrDefaultAsync(m => m.Id == messageId && m.ChatId == chatId, cancellationToken);
        if (message is null)
        {
            return Error.NotFound(Texts.T("Повідомлення не знайдено."));
        }

        return message.AuthorId == me ? message : Error.Forbidden(notOwn);
    }

    /// <summary>
    /// Loads a message as it is now and sends it to the members.
    /// </summary>
    /// <param name="chatId">The chat.</param>
    /// <param name="messageId">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The message as it is now.</returns>
    public async Task<Result<ChatMessageDto>> PublishChangedMessageAsync(Guid chatId, Guid messageId, CancellationToken cancellationToken)
    {
        var loaded = await GetMessagesAsync(db.ChatMessages.Where(m => m.Id == messageId && m.ChatId == chatId), null, cancellationToken);
        if (loaded.Count == 0)
        {
            return Error.NotFound(Texts.T("Повідомлення не знайдено."));
        }

        events.MessageChanged(await GetAudienceAsync(chatId, cancellationToken), loaded[0]);
        return loaded[0];
    }

    /// <summary>
    /// Projects messages for display with their authors, attachments and reactions (three queries in all).
    /// </summary>
    /// <param name="messages">The filtered and ordered messages.</param>
    /// <param name="reader">The member whose hidden messages become empty placeholders; <see langword="null"/> for
    /// messages pushed to all members.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The messages in the order of the query.</returns>
    public async Task<List<ChatMessageDto>> GetMessagesAsync(IQueryable<ChatMessage> messages, Guid? reader, CancellationToken cancellationToken)
    {
        var rows = await messages
            .AsNoTracking()
            .Select(static m => new
            {
                m.Id,
                m.ChatId,
                m.Sequence,
                Author = new PersonRow(m.AuthorId, m.Author!.LastName, m.Author.FirstName, m.Author.MiddleName, m.Author.PhotoId),
                ForwardedFrom = m.ForwardedFromId == null
                    ? null
                    : new PersonRow(m.ForwardedFrom!.Id, m.ForwardedFrom.LastName, m.ForwardedFrom.FirstName, m.ForwardedFrom.MiddleName, m.ForwardedFrom.PhotoId),
                m.Kind,
                m.Event,
                m.Body,
                m.Text,
                m.CreatedAt,
                m.EditedAt,
                m.IsDeleted,
                m.ClientId,
            })
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.ConvertAll(static r => r.Id);
        var attachments = (await db.ChatAttachments
                .AsNoTracking()
                .Where(a => ids.Contains(a.MessageId))
                .ToListAsync(cancellationToken))
            .OrderBy(static a => a.Position)
            .ToLookup(static a => a.MessageId);
        var reactions = (await db.ChatReactions
                .AsNoTracking()
                .Where(r => ids.Contains(r.MessageId))
                .Select(static r => new { r.MessageId, r.Kind, r.UserId, r.CreatedAt })
                .ToListAsync(cancellationToken))
            .ToLookup(static r => r.MessageId);
        var hidden = reader is { } readerId
            ? (await db.HiddenChatMessages
                .Where(h => h.UserId == readerId && ids.Contains(h.MessageId))
                .Select(static h => h.MessageId)
                .ToListAsync(cancellationToken)).ToHashSet()
            : [];

        var loaded = rows.ConvertAll(r => new ChatMessageDto(
            r.Id,
            r.ChatId,
            r.Sequence,
            r.Author.ToRef(),
            r.Kind,
            r.Event,
            r.Body,
            r.Text,
            r.CreatedAt,
            r.EditedAt,
            r.IsDeleted,
            r.ClientId,
            attachments[r.Id].Select(a => ToDto(r.ChatId, a)).ToList(),
            reactions[r.Id]
                .GroupBy(static x => x.Kind)
                .OrderBy(static g => g.Min(static x => x.CreatedAt))
                .Select(static g => new ChatReactionDto(g.Key, g.OrderBy(static x => x.CreatedAt).Select(static x => x.UserId).ToList()))
                .ToList(),
            ForwardedFrom: r.ForwardedFrom?.ToRef()));
        return loaded.ConvertAll(m => hidden.Contains(m.Id) ? Placeholder(m) : m);

        static ChatMessageDto Placeholder(ChatMessageDto m)
            => m with { Body = string.Empty, Text = string.Empty, EditedAt = null, Attachments = [], Reactions = [], IsHidden = true, ForwardedFrom = null };

        ChatAttachmentDto ToDto(Guid chatId, ChatAttachment a) => new(
            a.Id,
            a.Kind,
            a.FileName,
            a.ContentType,
            a.Size,
            a.Width,
            a.Height,
            GetAttachmentUrl(organization.Current?.Code, chatId, a.Id, thumbnail: false),
            a.ThumbnailKey is null ? null : GetAttachmentUrl(organization.Current?.Code, chatId, a.Id, thumbnail: true));
    }

    /// <summary>
    /// Checks and stores the files of a message.
    /// </summary>
    /// <param name="uploads">The uploaded files.</param>
    /// <param name="stored">Collects the keys of the stored files (deleted again when sending fails).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The attachments.</returns>
    public async Task<Result<IReadOnlyList<ChatAttachment>>> SaveAttachmentsAsync(IReadOnlyList<FileUpload> uploads, List<string> stored, CancellationToken cancellationToken)
    {
        var result = await attachmentStore.StoreAsync(
            uploads,
            StorageCategory,
            AuditTrail.Organization,
            ChatMessage.MaxAttachments,
            static extension => Texts.T("Файли типу «{0}» не можна надсилати в чат.", extension),
            stored,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        return Result<IReadOnlyList<ChatAttachment>>.Success(result.Value.Select(static f => new ChatAttachment(
            f.ThumbnailKey is null ? ChatAttachmentKind.File : ChatAttachmentKind.Image,
            f.FileName,
            f.ContentType,
            f.Size,
            f.StorageKey,
            f.ThumbnailKey,
            f.Width,
            f.Height)).ToList());
    }

    /// <summary>
    /// Holds the space of the files of a message while they are stored.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="uploads">The uploaded files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The space (dispose it after the save), or the refusal of a quota.</returns>
    public Task<Result<StorageLease>> ReserveAsync(Guid author, IReadOnlyList<FileUpload> uploads, CancellationToken cancellationToken)
        => quota.ReserveAsync(db, Kept, author, uploads.Sum(static f => f.Length), cancellationToken);

    /// <summary>
    /// Checks that a person has room for the files their forwarded messages will name (inside the transaction that saves
    /// them). The disk does not grow, but the files live on when the first author deletes theirs, so they count for whoever
    /// forwards them too — each once, and none that is theirs already.
    /// </summary>
    /// <param name="author">The person who forwards.</param>
    /// <param name="shared">The attachments of the original messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckSharedFilesAsync(Guid author, IReadOnlyCollection<ChatAttachment> shared, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shared);
        if (shared.Count == 0)
        {
            return null;
        }

        var keys = shared.Select(static a => a.StorageKey).Distinct(StringComparer.Ordinal).ToList();
        var mine = await db.ChatAttachments
            .Where(a => keys.Contains(a.StorageKey) && db.Set<ChatMessage>().Any(m => m.Id == a.MessageId && m.AuthorId == author))
            .Select(static a => a.StorageKey)
            .Distinct()
            .ToListAsync(cancellationToken);
        var size = shared.DistinctBy(static a => a.StorageKey).Where(a => !mine.Contains(a.StorageKey)).Sum(static a => a.Size);
        return await quota.CheckAsync(db, Kept, author, size, sizeForEveryone: 0, cancellationToken);
    }

    /// <summary>
    /// Locks the attachments of messages against their deletion until the end of the transaction (their chat first, like
    /// the deletion of a chat, so the two never wait for each other).
    /// </summary>
    /// <param name="chatId">The chat of the messages.</param>
    /// <param name="messageIds">The messages.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task LockAttachmentsAsync(Guid chatId, List<Guid> messageIds, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT id FROM chats WHERE id = {chatId} FOR KEY SHARE", cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT id FROM chat_attachments WHERE chat_id = {chatId} AND message_id = ANY({messageIds.ToArray()}) ORDER BY id FOR KEY SHARE", cancellationToken);
    }

    /// <summary>
    /// Deletes the stored files of removed attachments no other attachment names (called after the save that removed
    /// them). No new one can name such a file any more: a forwarded message takes its files only from an attachment it
    /// holds locked (<see cref="LockAttachmentsAsync"/>), so it was saved before the removal, or found nothing. Two
    /// removals of the last two attachments at once may both delete the file, which is harmless.
    /// </summary>
    /// <param name="removed">The removed attachments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    public async Task DeleteUnusedFilesAsync(IReadOnlyCollection<ChatAttachment> removed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(removed);
        if (removed.Count == 0)
        {
            return;
        }

        var keys = removed.Select(static a => a.StorageKey).Distinct(StringComparer.Ordinal).ToList();

        // The rows are gone: a cancelled request must not leave their files behind.
        var used = await db.ChatAttachments.Where(a => keys.Contains(a.StorageKey)).Select(static a => a.StorageKey).Distinct().ToListAsync(CancellationToken.None);
        await DeleteFilesAsync(removed.Where(a => !used.Contains(a.StorageKey)).SelectMany(static a => new[] { a.StorageKey, a.ThumbnailKey }).OfType<string>(), cancellationToken);
    }

    /// <summary>
    /// Deletes stored files; a file that cannot be deleted stays (it is unreachable without its row).
    /// </summary>
    /// <param name="keys">The storage keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when deleted.</returns>
    public Task DeleteFilesAsync(IEnumerable<string> keys, CancellationToken cancellationToken) => attachmentStore.DeleteAsync(keys, cancellationToken);

    /// <summary>
    /// Deletes the files stored for a message that was not saved; those a saved message names after all stay (a failure after the
    /// commit: a lost answer, an interceptor, loading the answer, a cancelled request).
    /// </summary>
    /// <param name="keys">The storage keys.</param>
    /// <returns>A task that completes when the files are dealt with.</returns>
    public Task DeleteUnsavedFilesAsync(IReadOnlyCollection<string> keys) => attachmentStore.DeleteUnnamedAsync(new ChatFileReferences(), db, keys);

    /// <summary>
    /// A change of a chat for its system note.
    /// </summary>
    /// <param name="Event">What happened.</param>
    /// <param name="Details">The new title or the names of the people concerned.</param>
    /// <param name="Removed">The people no longer in the chat.</param>
    public sealed record ChatChange(ChatEvent Event, string? Details, IReadOnlyList<Guid> Removed);

    /// <summary>
    /// A person projected from the database.
    /// </summary>
    /// <param name="Id">The identifier.</param>
    /// <param name="LastName">The last name.</param>
    /// <param name="FirstName">The first name.</param>
    /// <param name="MiddleName">The patronymic.</param>
    /// <param name="PhotoId">The profile photo.</param>
    public sealed record PersonRow(Guid Id, string LastName, string FirstName, string? MiddleName, Guid? PhotoId)
    {
        /// <summary>
        /// Converts the row into a reference.
        /// </summary>
        /// <returns>The reference.</returns>
        public UserRefDto ToRef() => new(Id, MiddleName is null ? $"{LastName} {FirstName}" : $"{LastName} {FirstName} {MiddleName}", PhotoId);
    }
}
