using ODC.Modules.Communication.Tickets.Commands.AssignTicket;
using ODC.Modules.Communication.Tickets.Commands.ChangeTicketStatus;
using ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;
using ODC.Modules.Communication.Tickets.Commands.CommentOnTicket;
using ODC.Modules.Communication.Tickets.Commands.SubmitTicket;
using ODC.Modules.Communication.Tickets.Queries.DownloadTicketAttachment;
using ODC.Modules.Communication.Tickets.Queries.GetTicket;
using ODC.Modules.Communication.Tickets.Queries.GetTicketHistory;
using ODC.Modules.Communication.Tickets.Queries.ListTickets;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Communication.Tickets.Endpoints;

/// <summary>
/// Requests to the support: everyone writes and reads their own, the people who handle them see all.
/// </summary>
internal static class TicketsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/tickets</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapTickets(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/tickets")
            .WithTags("Tickets")
            .MapEndpoint<ListMyTicketsEndpoint>()
            .MapEndpoint<ListAllTicketsEndpoint>()
            .MapEndpoint<ListTicketHandlersEndpoint>()
            .MapEndpoint<SubmitTicketEndpoint>()
            .MapEndpoint<GetTicketEndpoint>()
            .MapEndpoint<GetTicketHistoryEndpoint>()
            .MapEndpoint<CommentOnTicketEndpoint>()
            .MapEndpoint<AssignTicketEndpoint>()
            .MapEndpoint<ChangeTicketStatusEndpoint>()
            .MapEndpoint<ClassifyTicketEndpoint>()
            .MapEndpoint<DownloadTicketAttachmentEndpoint>()
            .MapEndpoint<DownloadTicketAttachmentThumbnailEndpoint>();
}
