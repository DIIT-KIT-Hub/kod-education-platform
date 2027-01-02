using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.OfferDealRoomFile;

/// <summary>
/// <c>POST /api/v1/deal-rooms/{id}/offers</c>.
/// </summary>
internal sealed class OfferDealRoomFileEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/offers", HandleAsync)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Offers)
            .LimitRequestSize(DocumentFileRules.MaxDocumentRequestSize);

    /// <summary>
    /// Offers a file in an open deal room (multipart form with the file), a guest too. It is no document until a lead accepts
    /// it, and is deleted after 30 days without a decision. At most 20 files and 200 MB of a room wait (400
    /// <c>deal_room_offer_limit</c>).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="file">The file.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the offer.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IFormFile? file,
        IRequestHandler<OfferDealRoomFileCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var result = await handler.HandleAsync(
            new OfferDealRoomFileCommand(id, file is null ? null : new FileUpload(content!, file.FileName, file.ContentType, file.Length)),
            cancellationToken);
        return result.ToCreated(offer => $"{ApiRoutes.Root}/deal-rooms/{id}/offers/{offer}/file");
    }
}
