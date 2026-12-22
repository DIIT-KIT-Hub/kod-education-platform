using ODC.Modules.Communication.Contracts.Dtos;
using ODC.Modules.Communication.Tickets.Domain;
using ODC.Modules.Communication.Tickets.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Communication.Tickets.Queries.GetTicket;

/// <summary>
/// A request with its history and what the current user may do with it.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Number">The number shown to people.</param>
/// <param name="Subject">The subject.</param>
/// <param name="Category">What it is about.</param>
/// <param name="Priority">How urgent it is.</param>
/// <param name="Status">The state.</param>
/// <param name="Author">The author.</param>
/// <param name="AuthorPosition">The main position of the author (for the handlers).</param>
/// <param name="AuthorEmail">The e-mail of the author (for the handlers).</param>
/// <param name="Assignee">The handler who works on it.</param>
/// <param name="CreatedAt">The moment it was submitted.</param>
/// <param name="LastActivityAt">The moment of the last message or change.</param>
/// <param name="Description">The first message when the messages no longer begin with it.</param>
/// <param name="Messages">The newest entries of the history, oldest first; a history that fits begins with the description.</param>
/// <param name="HasEarlier">Whether the history has entries before these (read with the history of the request).</param>
/// <param name="IsMine">Whether the current user submitted it.</param>
/// <param name="CanManage">Whether the current user handles requests (state, handler, category).</param>
/// <param name="CanReply">Whether the current user may write in it now.</param>
/// <param name="CanClose">Whether the current user may close it.</param>
public sealed record TicketDetailsDto(
    Guid Id,
    int Number,
    string Subject,
    TicketCategory Category,
    TicketPriority Priority,
    TicketStatus Status,
    UserRefDto Author,
    string? AuthorPosition,
    string? AuthorEmail,
    UserRefDto? Assignee,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt,
    TicketMessageDto? Description,
    IReadOnlyList<TicketMessageDto> Messages,
    bool HasEarlier,
    bool IsMine,
    bool CanManage,
    bool CanReply,
    bool CanClose);
