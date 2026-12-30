using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;

/// <summary>
/// <c>PUT /api/v1/saved-routes/{id}</c>.
/// </summary>
internal sealed class UpdateSavedRouteEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync);

    /// <summary>
    /// Changes a saved route (one's own; a shared one needs <c>documents.routes</c>). Documents stay as they are (409 <c>concurrency</c> for another
    /// revision).
    /// </summary>
    /// <param name="id">The saved route.</param>
    /// <param name="body">The route.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateSavedRouteRequestDto body,
        IRequestHandler<UpdateSavedRouteCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(
            new UpdateSavedRouteCommand(id, body.Name, body.IsShared!.Value, new SignatureChoiceDto(body.SignatureFormat, body.SignaturePackaging, body.SignatureLevel, body.SignatureInternational!.Value), RouteStageInputDto.Read(body.Stages), body.ForTypeId, body.Revision),
            cancellationToken)).ToNoContent();
}
