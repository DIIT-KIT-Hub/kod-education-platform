using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Attachments.Services;
using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Services;

/// <summary>
/// What the request slices share: who may see a request (its author or a handler), who hears about a change, the list
/// projection and the files of messages.
/// </summary>
/// <param name="db">The master database (the requests).</param>
/// <param name="across">Finds who handles requests (in every organization).</param>
/// <param name="currentUser">The current user.</param>
/// <param name="attachmentStore">Checks and stores the files of messages.</param>
/// <param name="quota">Holds the space of uploads.</param>
internal sealed class TicketService(MasterDbContext db, IAcrossOrganizations across, ICurrentUser currentUser, AttachmentStore attachmentStore, StorageQuota quota)
{
    /// <summary>
    /// The most entries of a history in one answer.
    /// </summary>
    public const int HistoryPageSize = 100;

    /// <summary>
    /// The storage folder of request files: the platform's (<c>CommunicationModule.Data</c> declares it).
    /// </summary>
    public const string StorageCategory = "tickets";

    /// <summary>
    /// Gets a value indicating whether the current user handles requests.
    /// </summary>
    public bool IsHandler => currentUser.Has(Permissions.Tickets.Manage);

    /// <summary>
    /// Gets how the files of requests are added up.
    /// </summary>
    private StoredSizes Kept => new(
        StorageArea.Requests,
        async (person, cancellationToken) => await db.TicketAttachments
            .Where(a => db.Set<TicketMessage>().Any(m => m.Id == a.MessageId && m.AuthorId == person))
            .SumAsync(static a => (long?)a.Size, cancellationToken) ?? 0,
        async cancellationToken => await db.TicketAttachments.SumAsync(static a => (long?)a.Size, cancellationToken) ?? 0);

    /// <summary>
    /// The error of a request the current user cannot see.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Звернення не знайдено."));

    /// <summary>
    /// Builds the address of a request file.
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="attachmentId">The file.</param>
    /// <param name="thumbnail">Whether the thumbnail is meant.</param>
    /// <returns>The address.</returns>
    public static string GetAttachmentUrl(Guid ticketId, Guid attachmentId, bool thumbnail)
        => $"{ApiRoutes.Root}/tickets/{ticketId}/attachments/{attachmentId}{(thumbnail ? "/thumb" : string.Empty)}";

    /// <summary>
    /// Applies the search and the filters and sorts a request list.
    /// </summary>
    /// <param name="tickets">The requests.</param>
    /// <param name="query">The search, filters and sorting.</param>
    /// <param name="me">The current user.</param>
    /// <returns>The ordered query.</returns>
    public static IQueryable<Ticket> Filter(IQueryable<Ticket> tickets, TicketQuery query, Guid me)
    {
        if (query.Status is { } status)
        {
            tickets = tickets.Where(t => t.Status == status);
        }

        if (query.Category is { } category)
        {
            tickets = tickets.Where(t => t.Category == category);
        }

        if (query.OpenOnly == true)
        {
            tickets = tickets.Where(static t => t.Status != TicketStatus.Resolved && t.Status != TicketStatus.Closed);
        }

        if (query.AssignedToMe == true)
        {
            tickets = tickets.Where(t => t.AssigneeId == me);
        }

        if (query.Search is { } search)
        {
            var term = search.TrimStart('#', '№').Trim();
            if (int.TryParse(term, CultureInfo.InvariantCulture, out var number))
            {
                tickets = tickets.Where(t => t.Number == number || t.Subject.Contains(term));
            }
            else
            {
                // Every word stands in the subject or in the author's name or address, so both names together find the author.
                foreach (var word in SearchPattern.WordsOf(term))
                {
                    var address = EmailAddress.SearchTerm(word);
                    tickets = tickets.Where(t =>
                        t.Subject.Contains(word)
                        || t.Author!.LastName.Contains(word)
                        || t.Author.FirstName.Contains(word)
                        || (t.Author.MiddleName != null && t.Author.MiddleName.Contains(word))
                        || t.Author.Email!.Contains(address));
                }
            }
        }

        return Order(tickets, query);
    }

    /// <summary>
    /// The identifiers of the active people who handle requests (<c>tickets.manage</c>).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The identifiers.</returns>
    public Task<List<Guid>> GetHandlerIdsAsync(CancellationToken cancellationToken)
        => across.FindHoldersAsync(Permissions.Tickets.Manage, cancellationToken);

    /// <summary>
    /// Projects requests for a list.
    /// </summary>
    /// <param name="tickets">The ordered requests.</param>
    /// <returns>The query.</returns>
    public IQueryable<TicketListItemDto> MapToListItems(IQueryable<Ticket> tickets) => tickets.Select(t => new TicketListItemDto(
        t.Id,
        t.Number,
        t.Subject,
        t.Category,
        t.Priority,
        t.Status,
        new UserRefDto(t.AuthorId, t.Author!.LastName + " " + t.Author.FirstName + (t.Author.MiddleName != null ? " " + t.Author.MiddleName : string.Empty), t.Author.PhotoId),
        t.AssigneeId == null
            ? null
            : new UserRefDto(t.Assignee!.Id, t.Assignee.LastName + " " + t.Assignee.FirstName + (t.Assignee.MiddleName != null ? " " + t.Assignee.MiddleName : string.Empty), t.Assignee.PhotoId),
        t.CreatedAt,
        t.LastActivityAt,
        db.Set<TicketMessage>().Count(m => m.TicketId == t.Id && m.Kind == TicketMessageKind.Comment),
        db.Set<TicketMessage>()
            .Where(m => m.TicketId == t.Id && m.Kind == TicketMessageKind.Comment)
            .OrderByDescending(static m => m.CreatedAt)
            .Select(static m => m.AuthorId)
            .FirstOrDefault() == t.AuthorId));

    /// <summary>
    /// Loads a request for a change when the current user may see it (its author or a handler).
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="me">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked request, or <see langword="null"/>.</returns>
    public async Task<Ticket?> GetVisibleAsync(Guid id, Guid me, CancellationToken cancellationToken)
    {
        var handler = IsHandler;
        return await db.Tickets.FirstOrDefaultAsync(t => t.Id == id && (handler || t.AuthorId == me), cancellationToken);
    }

    /// <summary>
    /// Gets the full name of a person.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name.</returns>
    public async Task<string> GetNameAsync(Guid userId, CancellationToken cancellationToken)
        => await db.Users
            .Where(u => u.Id == userId)
            .Select(static u => u.LastName + " " + u.FirstName + (u.MiddleName != null ? " " + u.MiddleName : string.Empty))
            .FirstOrDefaultAsync(cancellationToken) ?? string.Empty;

    /// <summary>
    /// Holds the space of the files of a message while they are stored (audit RATE-01).
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="uploads">The uploaded files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The space (dispose it after the save), or the refusal of a quota.</returns>
    public Task<Result<StorageLease>> ReserveAsync(Guid author, IReadOnlyList<FileUpload> uploads, CancellationToken cancellationToken)
        => quota.ReserveAsync(db, Kept, author, uploads.Sum(static f => f.Length), cancellationToken);

    /// <summary>
    /// Checks and stores the files of a message.
    /// </summary>
    /// <param name="uploads">The uploaded files.</param>
    /// <param name="stored">Collects the keys of the stored files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The attachments.</returns>
    public async Task<Result<IReadOnlyCollection<TicketAttachment>>> SaveAttachmentsAsync(IReadOnlyList<FileUpload> uploads, List<string> stored, CancellationToken cancellationToken)
    {
        var result = await attachmentStore.StoreAsync(
            uploads,
            StorageCategory,
            AuditTrail.Platform,
            TicketMessage.MaxAttachments,
            static extension => Texts.T("Файли типу «{0}» не можна додати до звернення.", extension),
            stored,
            cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        return Result<IReadOnlyCollection<TicketAttachment>>.Success(
            [.. result.Value.Select(static f => new TicketAttachment(f.FileName, f.ContentType, f.Size, f.StorageKey, f.ThumbnailKey, f.Width, f.Height))]);
    }

    /// <summary>
    /// Deletes stored files after a failed message.
    /// </summary>
    /// <param name="stored">The keys of the stored files.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the files are gone.</returns>
    public Task DeleteAttachmentsAsync(List<string> stored, CancellationToken cancellationToken) => attachmentStore.DeleteAsync(stored, cancellationToken);

    /// <summary>
    /// Loads a part of the history of a request with its files: the newest <see cref="HistoryPageSize"/> entries, or
    /// those right before an entry the client has (audit RATE-05: a history has no upper limit).
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="authorId">The author of the request.</param>
    /// <param name="before">The entry the part ends before; <see langword="null"/> for the newest part.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries, oldest first, and whether older ones remain.</returns>
    public async Task<TicketHistoryDto> GetHistoryAsync(Guid ticketId, Guid authorId, Guid? before, CancellationToken cancellationToken)
    {
        var history = db.TicketMessages.AsNoTracking().Where(m => m.TicketId == ticketId);
        if (before is { } end)
        {
            var pivot = await history
                .Where(m => m.Id == end)
                .Select(static m => new { m.CreatedAt, Rank = m.Kind == TicketMessageKind.Comment ? 0 : 1 })
                .FirstOrDefaultAsync(cancellationToken);
            if (pivot is null)
            {
                return new TicketHistoryDto([], false);
            }

            var (moment, rank) = (pivot.CreatedAt, pivot.Rank);
            history = history.Where(m => EF.Functions.LessThan(
                ValueTuple.Create(m.CreatedAt, m.Kind == TicketMessageKind.Comment ? 0 : 1, m.Id),
                ValueTuple.Create(moment, rank, end)));
        }

        var entries = await ReadAsync(
            ticketId,
            authorId,
            history
                .OrderByDescending(static m => m.CreatedAt)
                .ThenByDescending(static m => m.Kind == TicketMessageKind.Comment ? 0 : 1)
                .ThenByDescending(static m => m.Id)
                .Take(HistoryPageSize + 1),
            cancellationToken);
        var hasEarlier = entries.Count > HistoryPageSize;
        if (hasEarlier)
        {
            entries.RemoveAt(HistoryPageSize);
        }

        entries.Reverse();
        return new TicketHistoryDto(entries, hasEarlier);
    }

    /// <summary>
    /// Loads the description of a request: the first message its author wrote.
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="authorId">The author of the request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The description.</returns>
    public async Task<TicketMessageDto?> GetDescriptionAsync(Guid ticketId, Guid authorId, CancellationToken cancellationToken)
    {
        var first = db.TicketMessages
            .AsNoTracking()
            .Where(m => m.TicketId == ticketId && m.Kind == TicketMessageKind.Comment)
            .OrderBy(static m => m.CreatedAt)
            .ThenBy(static m => m.Id)
            .Take(1);
        return (await ReadAsync(ticketId, authorId, first, cancellationToken)).FirstOrDefault();
    }

    /// <summary>
    /// Sorts a request list. Enums are stored as names: the category, the urgency and the state are ordered by their
    /// meaning (as the forms and the filters list them), not alphabetically. The requests nobody handles stand last by the
    /// assignee in both directions.
    /// </summary>
    /// <param name="tickets">The requests.</param>
    /// <param name="query">The sorting.</param>
    /// <returns>The ordered query.</returns>
    private static IQueryable<Ticket> Order(IQueryable<Ticket> tickets, TicketQuery query) => (query.SortBy switch
    {
        "number" => tickets.OrderByDirection(static t => t.Number, query.IsDescending),
        "created" => tickets.OrderByDirection(static t => t.CreatedAt, query.IsDescending),
        "category" => tickets.OrderByDirection(
                static t => t.Category == TicketCategory.Bug ? 0 : t.Category == TicketCategory.Suggestion ? 1 : t.Category == TicketCategory.Question ? 2 : t.Category == TicketCategory.Access ? 3 : 4,
                query.IsDescending)
            .ThenByDescending(static t => t.LastActivityAt),
        "priority" => tickets.OrderByDirection(
                static t => t.Priority == TicketPriority.Critical ? 3 : t.Priority == TicketPriority.High ? 2 : t.Priority == TicketPriority.Normal ? 1 : 0,
                query.IsDescending)
            .ThenByDescending(static t => t.LastActivityAt),
        "status" => tickets.OrderByDirection(
                static t => t.Status == TicketStatus.New ? 0 : t.Status == TicketStatus.InProgress ? 1 : t.Status == TicketStatus.WaitingForAuthor ? 2 : t.Status == TicketStatus.Resolved ? 3 : 4,
                query.IsDescending)
            .ThenByDescending(static t => t.LastActivityAt),
        "author" => (query.IsDescending
                ? tickets.OrderByDescending(static t => t.Author!.LastName).ThenByDescending(static t => t.Author!.FirstName).ThenByDescending(static t => t.Author!.MiddleName)
                : tickets.OrderBy(static t => t.Author!.LastName).ThenBy(static t => t.Author!.FirstName).ThenBy(static t => t.Author!.MiddleName))
            .ThenByDescending(static t => t.LastActivityAt),
        "assignee" => OrderByAssignee(tickets.OrderBy(static t => t.AssigneeId == null), query.IsDescending)
            .ThenByDescending(static t => t.LastActivityAt),
        _ => tickets.OrderByDirection(static t => t.LastActivityAt, query.SortBy != "updated" || query.IsDescending),
    }).ThenById();

    /// <summary>
    /// Goes on ordering requests by the name of whoever handles them.
    /// </summary>
    /// <param name="tickets">The requests, those nobody handles last.</param>
    /// <param name="descending">Whether the last name comes first.</param>
    /// <returns>The ordered query.</returns>
    private static IOrderedQueryable<Ticket> OrderByAssignee(IOrderedQueryable<Ticket> tickets, bool descending)
        => descending
            ? tickets.ThenByDescending(static t => t.Assignee!.LastName).ThenByDescending(static t => t.Assignee!.FirstName).ThenByDescending(static t => t.Assignee!.MiddleName)
            : tickets.ThenBy(static t => t.Assignee!.LastName).ThenBy(static t => t.Assignee!.FirstName).ThenBy(static t => t.Assignee!.MiddleName);

    /// <summary>
    /// Reads entries of a history with their files.
    /// </summary>
    /// <param name="ticketId">The request.</param>
    /// <param name="authorId">The author of the request.</param>
    /// <param name="entries">The ordered entries.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries in that order.</returns>
    private async Task<List<TicketMessageDto>> ReadAsync(Guid ticketId, Guid authorId, IQueryable<TicketMessage> entries, CancellationToken cancellationToken)
    {
        var rows = await entries
            .Select(static m => new
            {
                m.Id,
                m.Kind,
                m.AuthorId,
                Author = new UserRefDto(m.AuthorId, m.Author!.LastName + " " + m.Author.FirstName + (m.Author.MiddleName != null ? " " + m.Author.MiddleName : string.Empty), m.Author.PhotoId),
                m.Body,
                m.Status,
                m.CreatedAt,
            })
            .ToListAsync(cancellationToken);
        var ids = rows.ConvertAll(static r => r.Id);
        var attachments = (await db.TicketAttachments
                .AsNoTracking()
                .Where(a => a.TicketId == ticketId && ids.Contains(a.MessageId))
                .OrderBy(static a => a.Position)
                .ToListAsync(cancellationToken))
            .ToLookup(static a => a.MessageId);

        return rows.ConvertAll(r => new TicketMessageDto(
            r.Id,
            r.Kind,
            r.Author,
            r.AuthorId == authorId,
            r.Body,
            r.Status,
            r.CreatedAt,
            attachments[r.Id].Select(a => new TicketAttachmentDto(
                    a.Id,
                    a.FileName,
                    a.ContentType,
                    a.Size,
                    a.ThumbnailKey is not null,
                    a.Width,
                    a.Height,
                    GetAttachmentUrl(ticketId, a.Id, thumbnail: false),
                    a.ThumbnailKey is null ? null : GetAttachmentUrl(ticketId, a.Id, thumbnail: true)))
                .ToList()));
    }
}
