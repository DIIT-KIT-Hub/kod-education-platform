using ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;
using ODC.Modules.Documents.Deals.Commands.CreateDealRoom;
using ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;
using ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;
using ODC.Modules.Documents.Deals.Commands.RemoveDealRoomMember;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;
using ODC.Modules.Documents.Deals.Commands.SetDealRoomState;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;
using ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;
using ODC.Modules.Documents.Deals.Queries.DownloadDealRoomOffer;
using ODC.Modules.Documents.Deals.Queries.ExportDealRoomTimeline;
using ODC.Modules.Documents.Deals.Queries.GetDealRoom;
using ODC.Modules.Documents.Deals.Queries.GetDealRoomTimeline;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomDocumentCandidates;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomDocuments;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomMemberCandidates;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomMembers;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomOffers;
using ODC.Modules.Documents.Deals.Queries.ListDealRooms;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomsEverywhere;
using ODC.Modules.Documents.Deals.Queries.ListDealRoomUnits;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Deals.Endpoints;

/// <summary>
/// The deal rooms: people of several organizations around the documents of one deal. Reading one needs no permission but a
/// place in it, so its guests reach it too; changing one needs <c>deals.manage</c>.
/// </summary>
internal static class DealRoomsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/deal-rooms</c> and <c>/api/v1/deal-room-exports</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDealRooms(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/deal-rooms")
            .WithTags("DealRooms")
            .MapEndpoint<ListDealRoomsEndpoint>()
            .MapEndpoint<ListDealRoomsEverywhereEndpoint>()
            .MapEndpoint<ListDealRoomUnitsEndpoint>()
            .MapEndpoint<CreateDealRoomEndpoint>()
            .MapEndpoint<GetDealRoomEndpoint>()
            .MapEndpoint<UpdateDealRoomEndpoint>()
            .MapEndpoint<SetDealRoomStateEndpoint>()
            .MapEndpoint<ListDealRoomMembersEndpoint>()
            .MapEndpoint<ListDealRoomMemberCandidatesEndpoint>()
            .MapEndpoint<AddDealRoomMembersEndpoint>()
            .MapEndpoint<SetDealRoomMemberRoleEndpoint>()
            .MapEndpoint<RemoveDealRoomMemberEndpoint>()
            .MapEndpoint<ListDealRoomDocumentsEndpoint>()
            .MapEndpoint<ListDealRoomDocumentCandidatesEndpoint>()
            .MapEndpoint<AddDealRoomDocumentEndpoint>()
            .MapEndpoint<UpdateDealRoomDocumentEndpoint>()
            .MapEndpoint<RemoveDealRoomDocumentEndpoint>()
            .MapEndpoint<GetDealRoomTimelineEndpoint>()
            .MapEndpoint<ListDealRoomOffersEndpoint>()
            .MapEndpoint<OfferDealRoomFileEndpoint>()
            .MapEndpoint<DownloadDealRoomOfferEndpoint>()
            .MapEndpoint<AcceptDealRoomOfferEndpoint>()
            .MapEndpoint<DeclineDealRoomOfferEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/deal-room-exports")
            .WithTags("DealRooms")
            .MapEndpoint<ExportDealRoomTimelineEndpoint>();
    }
}
